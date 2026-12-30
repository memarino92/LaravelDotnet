<?php

namespace LaravelDotnetReference;

use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;
use Symfony\Component\HttpFoundation\File\UploadedFile as SymfonyUpload;

require __DIR__.'/reference-validation/replay.php';
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Validation\Rules\Dimensions::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Dimensions.php')) throw new \RuntimeException('Installed dimensions builder differs from pinned source.');

class DimensionUpload extends SymfonyUpload
{
    public static function fake() { return new \stdClass; }
}
class DimensionCases
{
    public string $method = '';
    public array $rows = [], $builders = [], $messages = [];
    public function getIlluminateArrayTranslator() { return new Translator(new ArrayLoader, 'en'); }
    public function assertTrue($actual) { $this->record($actual, true); }
    public function assertFalse($actual) { $this->record($actual, false); }
    public function assertSame($expected, $actual)
    {
        if ($expected !== $actual) throw new \RuntimeException('Pinned assertion failed in '.$this->method);
        if ($this->method === 'testGeneratesTheCorrectValidationMessages') $this->messages[] = $actual;
        else $this->builders[] = ['source' => $this->method, 'declaration' => $actual];
    }
    public function capture(RecordingValidator $validator)
    {
        try { $actual = $validator->passes(); $this->record($actual, $actual); }
        catch (\Throwable $error) {
            RecordingValidator::$last = $validator; RecordingValidator::$operation = 'passes';
            $this->record(false, false);
            $this->rows[array_key_last($this->rows)]['exception'] = ['class'=>get_class($error),'message'=>$error->getMessage()];
        }
    }
    private function record($actual, $expected)
    {
        if ($actual !== $expected) throw new \RuntimeException('Pinned assertion failed in '.$this->method);
        $v = RecordingValidator::$last;
        $value = $v->originalData['x'] ?? null;
        $isFile = $value instanceof \Symfony\Component\HttpFoundation\File\File;
        $rules = $v->originalRules['x'];
        $declaration = is_array($rules) ? implode('|', $rules) : (string) $rules;
        $this->rows[] = [
            'source' => $this->method, 'file' => $isFile,
            'content' => $isFile ? base64_encode(file_get_contents($value->getRealPath())) : null,
            'value' => $isFile ? null : $value, 'rule' => $declaration,
            'valid' => RecordingValidator::$operation === 'passes' ? $expected : !$expected,
        ];
    }
}
$source = file_get_contents($argv[1].'/ValidationValidatorTest.php');
if (!preg_match('/    public function testValidateImageDimensions\(\)\s*\{.*?(?=\n    (?:#\[|public|protected) function|\n    #\[|\n\})/s', $source, $match)) throw new \RuntimeException('Missing pinned dimensions method.');
$method = str_replace("__DIR__.'/Fixtures/", var_export($argv[1].'/', true).".'", $match[0]);
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\DimensionUpload as UploadedFile; use Symfony\Component\HttpFoundation\File\File; use Illuminate\Validation\Rule as ValidationRule; use LaravelDotnetReference\RecordingValidator as Validator; class RasterDimensionCases extends DimensionCases {'.$method.'}');
$cases = new RasterDimensionCases;
$cases->method = 'testValidateImageDimensions'; $cases->testValidateImageDimensions();
$source = file_get_contents($argv[1].'/ValidationDimensionsRuleTest.php');
$start = strpos($source, '{', strpos($source, 'class ValidationDimensionsRuleTest'));
$body = substr($source, $start + 1, strrpos($source, '}') - $start - 1);
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\DimensionUpload as UploadedFile; use Illuminate\Translation\ArrayLoader; use Illuminate\Translation\Translator; use Illuminate\Validation\Rule; use Illuminate\Validation\Rules\Dimensions; use LaravelDotnetReference\RecordingValidator as Validator; class BuilderDimensionCases extends DimensionCases {'.$body.'}');
$builder = new BuilderDimensionCases;
foreach (get_class_methods($builder) as $method) if (str_starts_with($method, 'test')) { $builder->method = $method; $builder->$method(); }

$path = $argv[1].'/matrix.png';
$rules = ['width=3','height=2','min_width=3','max_width=3','min_height=2','max_height=2',
    'ratio=3/2','ratio=1.5','min_ratio=1.5','max_ratio=1.5','ratio=0','ratio=0/0','ratio=3/0','ratio=','ratio=nope',
    'ratio=1.5/2','ratio=3 /2','ratio=3/ 2','ratio=3/2.5','ratio=1e0','ratio=1.5junk',
    'min_ratio=-1','max_ratio=-1','width=3,width=2','width','width=','width=3junk','width=abc','width=03','width=3.0',
    'min_width=abc','max_width=abc','min_height=-2','max_height=-2','unknown=1','min_ratio=1/2,max_ratio=2/5'];
foreach ([[3,2],[4,2],[7,10],[64,65],[1366,768],[1,1],[1000,667],[10000,6667]] as [$width,$height]) {
    $content = substr_replace(file_get_contents($argv[1].'/image.png'), pack('NN', $width, $height), 16, 8);
    file_put_contents($path, $content);
    foreach ($rules as $rule) {
        $cases->method = 'dimensionConstraintMatrix';
        $cases->capture(new RecordingValidator($cases->getIlluminateArrayTranslator(), ['x'=>new SymfonyUpload($path, 'image.png', null, UPLOAD_ERR_OK, true)], ['x'=>'dimensions:'.$rule]));
    }
}
$cases->method = 'dimensionPresenceMatrix';
foreach ([null,'',' ',[],0,'file'] as $value) foreach (['dimensions:width=3','nullable|dimensions:width=3','required|dimensions:width=3','sometimes|dimensions:width=3'] as $rule)
    $cases->capture(new RecordingValidator($cases->getIlluminateArrayTranslator(), ['x'=>$value], ['x'=>$rule]));

$headers = [
    'png' => file_get_contents($argv[1].'/image.png'),
    'gif' => 'GIF89a'.pack('vv', 31, 17).str_repeat("\0", 22),
    'bmp' => 'BM'.pack('VvvVVVVvv', 54,0,0,54,40,31,17,1,24).str_repeat("\0",24),
    'jpeg' => "\xff\xd8\xff\xe0\x00\x06abcd\xff\xc0\x00\x0b\x08".pack('nn',17,31)."\x01\x01\x11\x00\xff\xd9",
    'webp-lossy' => 'RIFF'.pack('V', 22).'WEBPVP8 '.pack('V', 10)."\x10\0\0\x9d\x01\x2a".pack('vv',31,17),
    'webp-lossless' => 'RIFF'.pack('V', 18).'WEBPVP8L'.pack('V', 5)."\x2f".pack('V',30|(16<<14))."\0",
    'webp-extended' => 'RIFF'.pack('V', 22).'WEBPVP8X'.pack('V', 10).str_repeat("\0",4)."\x1e\0\0\x10\0\0",
];
$headerRows = [];
foreach ($headers as $name=>$content) {
    if (str_starts_with($name, 'webp')) $content = str_pad($content, 32, "\0");
    $sizes = @getimagesizefromstring($content);
    if (!$sizes) throw new \RuntimeException('Invalid owned header sample '.$name);
    $headerRows[] = ['name'=>$name,'content'=>base64_encode($content),'width'=>$sizes[0],'height'=>$sizes[1]];
    for ($length=0;$length<strlen($content);$length++) {
        $prefix = substr($content,0,$length); $sizes = @getimagesizefromstring($prefix);
        $headerRows[] = ['name'=>$name.'-prefix-'.$length,'content'=>base64_encode($prefix),'width'=>$sizes ? $sizes[0] : null,'height'=>$sizes ? $sizes[1] : null];
    }
}
file_put_contents($argv[2], json_encode(['builders'=>$builder->builders,'builderMessages'=>$builder->messages,'cases'=>$cases->rows,'headers'=>$headerRows], JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
