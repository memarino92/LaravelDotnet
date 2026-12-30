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
if (hash_file('sha256', (new \ReflectionClass(File::class))->getFileName()) !== hash_file('sha256', $argv[1].'/File.php')) throw new \RuntimeException('Installed file builder differs from pinned source.');
$container = Container::getInstance();
function resolve($abstract) { return Container::getInstance()->make($abstract); }
$container->bind('translator', fn () => new Translator(new ArrayLoader, 'en'));
Facade::setFacadeApplication($container);
(new ValidationServiceProvider($container))->register();
class TestUpload extends SymfonyUpload
{
    public static array $paths = [];
    public function __construct(string $name, private int $bytes, string $content = '')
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
    public function create($name, $kilobytes = 0) { return new TestUpload($name, (int) ($kilobytes * 1024)); }
    public function createWithContent($name, $content) { return new TestUpload($name, strlen($content), $content); }
}
class FileCases
{
    public string $method = '';
    public array $rows = [];
    protected function passes($rule, $values) { $this->replay($rule, $values, true, []); }
    protected function fails($rule, $values, $messages) { $this->replay($rule, $values, false, $messages); }
    private function replay($rule, $values, bool $expected, array $messages): void
    {
        foreach (Arr::wrap($values) as $value) {
            $validator = new RecordingValidator(resolve('translator'), ['my_file' => $value], ['my_file' => is_object($rule) ? clone $rule : $rule]);
            if ($validator->passes() !== $expected || $validator->messages()->all() !== $messages) throw new \RuntimeException('Pinned file assertion failed in '.$this->method);
            $declaration = $rule instanceof File ? implode('|', (new \ReflectionMethod(File::class, 'buildValidationRules'))->invoke($rule)) : $rule;
            $this->record($value, $declaration, $validator);
        }
    }
    public function matrix($value, string $declaration, bool $missing = false): void
    {
        $validator = new RecordingValidator(resolve('translator'), $missing ? [] : ['my_file' => $value], ['my_file' => $declaration]);
        $validator->passes();
        $this->record($value, $declaration, $validator, $missing);
    }
    private function record($value, string $declaration, RecordingValidator $validator, bool $missing = false): void
    {
        $this->rows[] = ['source' => $this->method, 'file' => $value instanceof TestUpload,
            'value' => $value instanceof TestUpload ? ['name' => $value->getClientOriginalName(), 'bytes' => $value->getSize()] : $value,
            'missing' => $missing, 'declaration' => $declaration, 'valid' => $validator->messages()->count() === 0, 'messages' => $validator->messages()->all()];
    }
}
$methods = ['testBasic', 'testSingleExtension', 'testMultipleExtensions', 'testSize', 'testBetween', 'testMin', 'testMinWithHumanReadableSize', 'testMax', 'testMaxWithHumanReadableSize', 'testMaxWithHumanReadableSizeAndMultipleValue'];
$source = file_get_contents($argv[1].'/ValidationFileRuleTest.php');
$declarations = '';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\).*?\n    \}\n/s', $source, $match)) throw new \RuntimeException('Missing pinned method '.$method);
    $declarations .= str_replace("__DIR__.'/Fixtures/image.png'", var_export($argv[1].'/image.png', true), $match[0]);
}
eval('namespace LaravelDotnetReference; use Illuminate\Validation\Rules\File; use LaravelDotnetReference\TestUpload as UploadedFile; class ReplayFileCases extends FileCases {'.$declarations.'}');
try {
    $cases = new ReplayFileCases;
    foreach ($methods as $method) { File::$defaultCallback = null; $cases->method = $method; $cases->$method(); }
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
    $invalidSizes = ['10xyz', "1kb\u{00a0}", "1\u{212a}B"];
    foreach ($invalidSizes as $size) {
        try { File::default()->max($size); }
        catch (\InvalidArgumentException) { continue; }
        throw new \RuntimeException('Pinned invalid size unexpectedly accepted.');
    }
    file_put_contents($argv[2], json_encode(['cases' => $cases->rows, 'invalidSizes' => $invalidSizes], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n");
} finally {
    foreach (TestUpload::$paths as $path) if (is_file($path)) unlink($path);
    File::$defaultCallback = null;
}
