<?php

namespace LaravelDotnetReference;

use Illuminate\Container\Container;
use Illuminate\Support\Arr;
use Illuminate\Support\Facades\Facade;
use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;
use Illuminate\Validation\Rules\File;
use Illuminate\Validation\ValidationServiceProvider;
use Symfony\Component\HttpFoundation\File\UploadedFile as SymfonyUpload;

require __DIR__.'/reference-validation/replay.php';
require $argv[1].'/MimeType.php';
if (hash_file('sha256', (new \ReflectionClass(File::class))->getFileName()) !== hash_file('sha256', $argv[1].'/File.php')) throw new \RuntimeException('Installed file builder differs from pinned source.');
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Validation\Rules\ImageFile::class))->getFileName()) !== hash_file('sha256', $argv[1].'/ImageFile.php')) throw new \RuntimeException('Installed image builder differs from pinned source.');
$manifest = json_decode(file_get_contents(__DIR__.'/upstream.json'), true, flags: JSON_THROW_ON_ERROR);
if (hash_file('sha256', (new \ReflectionClass(\Symfony\Component\Mime\MimeTypes::class))->getFileName()) !== $manifest['fixtures']['mime-extensions']['files']['MimeTypes.php']) throw new \RuntimeException('Installed MIME table differs from pinned source.');
$container = Container::getInstance();
function resolve($abstract) { return Container::getInstance()->make($abstract); }
$container->bind('translator', fn () => new Translator(new ArrayLoader, 'en'));
Facade::setFacadeApplication($container);
(new ValidationServiceProvider($container))->register();
class TestUpload extends SymfonyUpload
{
    public static array $paths = [];
    public function __construct(string $name, private int $bytes, public string $content = '')
    {
        $path = tempnam(sys_get_temp_dir(), 'laravel-file-ref-');
        self::$paths[] = $path;
        file_put_contents($path, $content);
        parent::__construct($path, $name, null, UPLOAD_ERR_OK, true);
    }
    public function getSize(): int|false { return $this->bytes; }
    public static function fake() { return new TestUploadFactory; }
}
class TestUploadFactory
{
    public static string $png;
    public function create($name, $kilobytes = 0)
    {
        $type = \Illuminate\Http\Testing\MimeType::from($name);
        return new ReportedMimeUpload($name, $type, (int) ($kilobytes * 1024));
    }
    public function createWithContent($name, $content) { return new TestUpload($name, strlen($content), $content); }
    // The image assertions inspect PNG MIME only; reuse the pinned real PNG rather than requiring GD.
    public function image($name) { return $this->createWithContent($name, self::$png); }
}
TestUploadFactory::$png = file_get_contents($argv[1].'/image.png');
class ReportedMimeUpload extends TestUpload
{
    public function __construct(string $name, public ?string $reportedMimeType, int $bytes = 0) { parent::__construct($name, $bytes); }
    public function getMimeType(): ?string { return $this->reportedMimeType; }
}
class FileCases
{
    public string $method = '';
    public array $rows = [];
    public array $contents = [];
    private ?\Throwable $expectedException = null;
    public ?string $expectedExceptionClass = null;
    public array $builderExceptions = [];
    protected function expectExceptionObject(\Throwable $exception): void { $this->expectedException = $exception; }
    protected function expectException(string $class): void { $this->expectedExceptionClass = $class; }
    protected function assertInstanceOf(string $class, $value): void { if (!$value instanceof $class) throw new \RuntimeException('Unexpected default file policy type.'); }
    protected function passes($rule, $values) { $this->replay($rule, $values, true, []); }
    protected function fails($rule, $values, $messages) { $this->replay($rule, $values, false, $messages); }
    private function replay($rule, $values, bool $expected, array $messages): void
    {
        foreach (Arr::wrap($values) as $value) {
            $validator = new RecordingValidator(resolve('translator'), ['my_file' => $value], ['my_file' => is_object($rule) ? clone $rule : $rule]);
            $declaration = $rule instanceof File ? implode('|', (new \ReflectionMethod(File::class, 'buildValidationRules'))->invoke($rule)) : (is_array($rule) ? implode('|', $rule) : $rule);
            try { $valid = $validator->passes(); }
            catch (\Throwable $exception) {
                if ($this->expectedException === null || get_class($exception) !== get_class($this->expectedException) || $exception->getMessage() !== $this->expectedException->getMessage()) throw $exception;
                $this->record($value, $declaration, $validator, exception: $exception);
                $this->expectedException = null;
                continue;
            }
            if ($this->expectedException !== null) throw new \RuntimeException('Expected file exception was not thrown.');
            if ($valid !== $expected || $validator->messages()->all() !== $messages) throw new \RuntimeException('Pinned file assertion failed in '.$this->method);
            $this->record($value, $declaration, $validator);
        }
    }
    public function matrix($value, string $declaration, bool $missing = false): void
    {
        $validator = new RecordingValidator(resolve('translator'), $missing ? [] : ['my_file' => $value], ['my_file' => $declaration]);
        $validator->passes();
        $this->record($value, $declaration, $validator, $missing);
    }
    public function applicationMatrix($value, string $declaration, bool $missing = false): void
    {
        $validator = new RecordingValidator(resolve('translator'), $missing ? [] : ['my_file' => $value], ['my_file' => $declaration]);
        $validator->addExtensions(['name_prefix' => static fn ($attribute, $value, $parameters) => $value instanceof SymfonyUpload && str_starts_with($value->getClientOriginalName(), $parameters[0])]);
        $validator->addImplicitExtensions(['always_fail' => static fn () => false]);
        $validator->passes();
        $this->record($value, $declaration, $validator, $missing);
        $this->rows[array_key_last($this->rows)]['applicationRules'] = true;
    }
    private function record($value, string $declaration, RecordingValidator $validator, bool $missing = false, ?\Throwable $exception = null): void
    {
        if (function_exists(__NAMESPACE__.'\\observeNativeFilePolicy')) observeNativeFilePolicy($this->method, $validator, $exception);
        $isFile = $value instanceof \Symfony\Component\HttpFoundation\File\File;
        $this->rows[] = ['source' => $this->method, 'file' => $isFile,
            'value' => $isFile ? ['name' => $value instanceof SymfonyUpload ? $value->getClientOriginalName() : $value->getFilename(), 'bytes' => $value->getSize()] : $value,
            'missing' => $missing, 'declaration' => $declaration, 'valid' => $exception === null && $validator->messages()->count() === 0, 'messages' => $exception === null ? $validator->messages()->all() : []];
        if ($exception !== null) $this->rows[array_key_last($this->rows)]['exception'] = ['class' => get_class($exception), 'message' => $exception->getMessage()];
        if ($value instanceof TestUpload && (str_contains($declaration, 'mime') || str_contains($declaration, 'image') || str_contains($declaration, 'encoding'))) {
            $key = hash('sha256', $value->content);
            $this->contents[$key] = base64_encode($value->content);
            $this->rows[array_key_last($this->rows)]['content'] = $key;
            if (str_contains($declaration, 'mime') || str_contains($declaration, 'image')) $this->rows[array_key_last($this->rows)]['mimeType'] = $value->getMimeType();
            if ($value instanceof ReportedMimeUpload) $this->rows[array_key_last($this->rows)]['reportedMimeType'] = $value->reportedMimeType;
        }
    }
}
$methods = ['testBasic', 'testSingleExtension', 'testMultipleExtensions', 'testSize', 'testBetween', 'testMin', 'testMinWithHumanReadableSize', 'testMax', 'testMaxWithHumanReadableSize', 'testMaxWithHumanReadableSizeAndMultipleValue',
    'testSingleMimetype', 'testMultipleMimeTypes', 'testSingleMime', 'testMultipleMimes', 'testMixOfMimetypesAndMimes', 'testImage', 'testImageFailsOnSvgByDefault', 'testEncoding', 'testEncodingWithInvalidParameter',
    'testMacro', 'testItCanSetDefaultUsing', 'testFileSizeConversionWithDifferentUnits', 'testItUsesTheCorrectValidationMessageForFile'];
$source = file_get_contents($argv[1].'/ValidationFileRuleTest.php');
$declarations = '';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\).*?\n    \}\n/s', $source, $match)) throw new \RuntimeException('Missing pinned method '.$method);
    $declarations .= str_replace(["__DIR__.'/Fixtures/image.png'", "__DIR__.'/Fixtures/image.svg'", "__DIR__.'/test.json'", '\\Illuminate\\Http\\File'],
        [var_export($argv[1].'/image.png', true), var_export($argv[1].'/image.svg', true), var_export($argv[1].'/test.json', true), '\\Symfony\\Component\\HttpFoundation\\File\\File'], $match[0]);
}
eval('namespace LaravelDotnetReference; use InvalidArgumentException; use Illuminate\Validation\Rule; use Illuminate\Validation\Rules\File; use LaravelDotnetReference\TestUpload as UploadedFile; class ReplayFileCases extends FileCases {'.$declarations.'}');
try {
    $cases = new ReplayFileCases;
    foreach ($methods as $method) {
        File::$defaultCallback = null; $cases->method = $method; $cases->expectedExceptionClass = null;
        $thrown = false;
        try { $cases->$method(); }
        catch (\Throwable $exception) {
            if ($cases->expectedExceptionClass === null || !$exception instanceof $cases->expectedExceptionClass) throw $exception;
            $cases->builderExceptions[] = ['source' => $method, 'class' => get_class($exception)];
            $thrown = true;
        }
        if ($cases->expectedExceptionClass !== null && !$thrown) throw new \RuntimeException('Expected builder exception was not thrown.');
    }
    File::$defaultCallback = null;
    $cases->method = 'fileApplicationRuleMatrix';
    $applicationRules = ['file|name_prefix:good', 'bail|file|name_prefix:good', 'nullable|file|name_prefix:good', 'file|always_fail|name_prefix:good', 'always_fail|file|name_prefix:good', 'sometimes|always_fail|file'];
    foreach ([null, '', ' ', [], 'filename.txt', new TestUpload('good.txt', 1), new TestUpload('bad.txt', 1)] as $value)
        foreach ($applicationRules as $rule) $cases->applicationMatrix($value, $rule);
    foreach ($applicationRules as $rule) $cases->applicationMatrix(null, $rule, true);
    $cases->method = 'fileSizeMatrix';
    foreach ([0, 1, 1023, 1024, 1025, 1536, 2048] as $bytes)
        foreach (['file', 'file|min:1', 'file|max:1', 'file|size:1', 'file|between:0.5,1.5'] as $rule) $cases->matrix(new TestUpload('foo.txt', $bytes), $rule);
    $cases->method = 'fileExtensionMatrix';
    foreach (['foo', 'foo.', 'foo.PNG', '.hidden', 'name.tar.gz', 'C:\\fakepath\\file.jpg', 'a.b/name', 'a/name.É', 'a.PHP', 'a.php3', 'a.php ', 'a.phtml', 'a.00', 'a.01', 'a.1e1', 'a.+1', 'a.0', 'a.php ', 'a.txt '] as $name)
        foreach (['png', 'PNG', 'php3', 'php,php3', 'jpg,png', '', '0', '1', '10', 'php ', 'php,php ', 'txt '] as $extensions) $cases->matrix(new TestUpload($name, 1), 'file|extensions:'.$extensions);
    $cases->method = 'fileHumanSizeMatrix';
    foreach (['5MB', ' 2gb ', '1Tb', '.5KB', '0.4kb', 'abcmb', '-0.4kb', '-0.5kb'] as $size) {
        $policy = File::default()->size($size);
        $declaration = implode('|', (new \ReflectionMethod(File::class, 'buildValidationRules'))->invoke($policy));
        $bytes = max(0, (int) ((new \ReflectionProperty(File::class, 'minimumFileSize'))->getValue($policy) * 1024));
        $cases->matrix(new TestUpload('foo.txt', $bytes), $declaration);
        $cases->rows[array_key_last($cases->rows)]['builderSize'] = $size;
    }
    $cases->method = 'filePresenceMatrix';
    foreach ([null, '', ' ', [], 0, 'foo'] as $value)
        foreach (['file', 'required|file', 'nullable|file', 'sometimes|required|file', 'file|min:3', 'bail|file|min:3'] as $rule) $cases->matrix($value, $rule);
    foreach (['file', 'required|file', 'nullable|file', 'sometimes|required|file'] as $rule) $cases->matrix(null, $rule, true);
    $cases->method = 'fileMimeContentMatrix';
    $contents = [file_get_contents($argv[1].'/image.png'), file_get_contents($argv[1].'/image.svg'), 'Hello World!', '%PDF-1.4'."\n".'1 0 obj<</Type/Catalog>>endobj'."\n%%EOF\n",
        "<?xml version=\"1.0\"?><root>document</root>\n", '{"document":true}', '', "\x00\x01\x02\x03\xff\xfe", "\xff\xd8\xff\xe0\x00\x10JFIF\x00\x01\x01\x00\x00\x01\x00\x01\x00\x00\xff\xd9",
        'GIF89a'.pack('vvCCC', 1, 1, 0, 0, 0),
        'BM'.pack('VvvV', 54, 0, 0, 54).pack('VVVvvVVVVVV', 40, 1, 1, 1, 24, 0, 0, 0, 0, 0, 0),
        'RIFF'.pack('V', 20).'WEBPVP8 '.pack('V', 8).str_repeat("\0", 8),
        pack('N', 24).'ftypavif'.pack('N', 0).'avifmif1',
        pack('N', 24).'ftypheic'.pack('N', 0).'heicmif1',
        pack('N', 24).'ftypmif1'.pack('N', 0).'mif1heif'];
    foreach ($contents as $content)
        foreach (['upload.txt', 'upload.png', 'upload.PHP', 'upload.php3', 'upload.php ', 'upload.php ', 'upload'] as $name)
            foreach (['mimes:png', 'mimes:txt', 'mimes:jpg', 'mimes:jpeg', 'mimes:php,txt', 'mimes:', 'mimes:PNG',
                'mimetypes:image/*', 'mimetypes:text/plain', 'mimetypes:application/pdf', 'mimetypes:image/png,php', 'mimetypes:*/*',
                'mimetypes:TEXT/PLAIN', 'mimetypes:', 'mimes:png|mimetypes:text/plain', 'bail|mimes:png|mimetypes:text/plain'] as $rule)
                $cases->matrix(new TestUpload($name, strlen($content), $content), 'file|'.$rule);
    $cases->method = 'fileMimePresenceMatrix';
    foreach ([null, '', ' ', [], 0, 'filename.png'] as $value)
        foreach (['file|mimes:png', 'file|mimetypes:image/*', 'nullable|file|mimes:png', 'bail|file|mimes:png'] as $rule) $cases->matrix($value, $rule);
    $builderTypes = [[], ['PNG'], ['png', 'image/png'], ['text/plain', 'png', 'image/*'], ['jpeg', 'jpg', 'jpeg']];
    foreach ($builderTypes as $types) {
        $cases->method = 'fileTypesBuilderMatrix';
        $policy = File::types($types)->extensions('PNG')->max(10);
        $declaration = implode('|', (new \ReflectionMethod(File::class, 'buildValidationRules'))->invoke($policy));
        $cases->matrix(new TestUpload('file.png', 0, file_get_contents($argv[1].'/image.png')), $declaration);
        $cases->rows[array_key_last($cases->rows)]['builderTypes'] = $types;
    }
    $cases->method = 'fileReportedMimeMatrix';
    $nullMimeDeprecations = 0;
    // Laravel calls explode(null) for an explicitly unknown MIME. Capture only that known upstream deprecation.
    set_error_handler(static function ($severity, $message) use (&$nullMimeDeprecations) {
        if ($severity !== E_DEPRECATED || !str_starts_with($message, 'explode(): Passing null to parameter #2')) return false;
        $nullMimeDeprecations++;
        return true;
    });
    try {
        foreach (['image/jpeg', 'IMAGE/PNG', 'application/x-unknown-port-test', null] as $type)
            foreach (['mimes:jpeg', 'mimes:jpg', 'mimes:JPEG', 'mimes:png', 'mimes:', 'mimetypes:image/*', 'mimetypes:*/*', 'mimetypes:', 'mimetypes:/*'] as $rule)
                $cases->matrix(new ReportedMimeUpload('upload.txt', $type), $rule);
    } finally { restore_error_handler(); }
    if ($nullMimeDeprecations !== 3) throw new \RuntimeException('Unexpected upstream null-MIME deprecation count.');
    $cases->method = 'fileImageContentMatrix';
    foreach ($contents as $content)
        foreach (['upload.txt', 'upload.svg', 'upload.php'] as $name)
            foreach (['image', 'image:allow_svg', 'image:ALLOW_SVG'] as $rule)
                $cases->matrix(new TestUpload($name, strlen($content), $content), 'file|'.$rule);
    $cases->method = 'fileImageReportedMimeMatrix';
    foreach (['image/png', 'image/jpeg', 'image/gif', 'image/bmp', 'image/x-bmp', 'image/x-ms-bmp', 'image/webp', 'image/avif', 'image/heic', 'image/heif', 'image/heic-sequence', 'image/heif-sequence',
        'image/svg+xml', 'image/x-icon', 'image/tiff', 'image/vnd.microsoft.icon', 'image/jxl', 'image/jp2', 'application/pdf', 'text/plain', null] as $type)
        foreach (['upload.txt', 'upload.php'] as $name)
            foreach (['image', 'image:allow_svg', 'image:php', 'image:ALLOW_SVG'] as $rule)
                $cases->matrix(new ReportedMimeUpload($name, $type), $rule);
    $cases->method = 'fileImagePresenceMatrix';
    foreach ([null, '', ' ', [], 0, 'filename.png'] as $value)
        foreach (['file|image', 'nullable|file|image', 'required|file|image', 'bail|file|image'] as $rule) $cases->matrix($value, $rule);
    foreach ([false, true] as $allowSvg) {
        $cases->method = 'fileImageBuilderMatrix';
        $policy = File::image($allowSvg)->extensions('PNG')->max(10);
        $declaration = implode('|', (new \ReflectionMethod(File::class, 'buildValidationRules'))->invoke($policy));
        $cases->matrix(new TestUpload('file.png', 0, file_get_contents($argv[1].'/image.png')), $declaration);
        $cases->rows[array_key_last($cases->rows)]['builderImage'] = $allowSvg;
    }
    $cases->method = 'fileEncodingPresenceMatrix';
    $nullEncodingDeprecations = 0;
    set_error_handler(static function ($severity, $message) use (&$nullEncodingDeprecations) {
        if ($severity !== E_DEPRECATED || !str_starts_with($message, 'mb_check_encoding(): Calling mb_check_encoding() without argument is deprecated')) return false;
        $nullEncodingDeprecations++;
        return true;
    });
    try {
        foreach ([null, '', ' ', [], 0, 1, 12, 1.5, 1e-7, 'A', ['A'], [123], ['A' => 123], ['AB' => 123]] as $value)
            foreach (['file|encoding:UTF-16', 'nullable|file|encoding:UTF-16', 'bail|file|encoding:UTF-16', 'encoding:UTF-16'] as $rule) $cases->matrix($value, $rule);
    } finally { restore_error_handler(); }
    if ($nullEncodingDeprecations !== 2) throw new \RuntimeException('Unexpected null-content encoding deprecation count.');
    $cases->method = 'fileEncodingBuilderMatrix';
    foreach ([null, '', '0', 'UTF-8', 'ascii', 'FOOBAR'] as $encoding) {
        $policy = File::default()->encoding($encoding)->max(10);
        $declaration = implode('|', (new \ReflectionMethod(File::class, 'buildValidationRules'))->invoke($policy));
        if ($encoding !== 'FOOBAR') {
            $cases->matrix(new TestUpload('file.txt', 0), $declaration);
            $cases->rows[array_key_last($cases->rows)]['builderEncoding'] = $encoding;
        }
    }
    $invalidSizes = ['10xyz', "1kb\u{00a0}", "1\u{212a}B"];
    foreach ($invalidSizes as $size) {
        try { File::default()->max($size); }
        catch (\InvalidArgumentException) { continue; }
        throw new \RuntimeException('Pinned invalid size unexpectedly accepted.');
    }
    file_put_contents($argv[2], json_encode(['cases' => $cases->rows, 'contents' => $cases->contents, 'invalidSizes' => $invalidSizes, 'builderExceptions' => $cases->builderExceptions], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n");
} finally {
    foreach (TestUpload::$paths as $path) if (is_file($path)) unlink($path);
    File::$defaultCallback = null;
}
