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
    public array $rows = [], $builders = [], $messages = [], $messageAssertions = [];
    public function getIlluminateArrayTranslator() { return new Translator(new ArrayLoader, 'en'); }
    public function assertTrue($actual) { $this->record($actual, true); }
    public function assertFalse($actual) { $this->record($actual, false); }
    public function assertSame($expected, $actual)
    {
        if ($expected !== $actual) throw new \RuntimeException('Pinned assertion failed in '.$this->method);
        if ($this->method === 'testNestedAttributesAreReplacedInDimensions') { $this->messageAssertions[] = $actual; return; }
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
        if ($this->method === 'testNestedAttributesAreReplacedInDimensions') {
            $this->rows[array_key_last($this->rows)]['messageTemplate'] = $v->getTranslator()->get('validation.dimensions');
            $this->rows[array_key_last($this->rows)]['message'] = $v->messages()->first('x');
        }
    }
}
$source = file_get_contents($argv[1].'/ValidationValidatorTest.php');
if (!preg_match('/    public function testValidateImageDimensions\(\)\s*\{.*?(?=\n    (?:#\[|public|protected) function|\n    #\[|\n\})/s', $source, $match)) throw new \RuntimeException('Missing pinned dimensions method.');
$method = $match[0];
if (!preg_match('/    public function testNestedAttributesAreReplacedInDimensions\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s', $source, $match)) throw new \RuntimeException('Missing pinned dimension message method.');
$method .= $match[0];
$method = str_replace("__DIR__.'/Fixtures/", var_export($argv[1].'/', true).".'", $method);
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\DimensionUpload as UploadedFile; use Symfony\Component\HttpFoundation\File\File; use Illuminate\Validation\Rule as ValidationRule; use LaravelDotnetReference\RecordingValidator as Validator; class RasterDimensionCases extends DimensionCases {'.$method.'}');
$cases = new RasterDimensionCases;
$cases->method = 'testValidateImageDimensions'; $cases->testValidateImageDimensions();
$cases->method = 'testNestedAttributesAreReplacedInDimensions'; $cases->testNestedAttributesAreReplacedInDimensions();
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
    'psd' => '8BPS'.pack('n',1).str_repeat("\0",6).pack('nNNnn',3,17,31,8,3),
    'ico' => pack('vvv',0,1,1).pack('CCCCvvVV',31,17,0,0,1,32,100,22),
    'ico-256' => pack('vvv',0,1,1).pack('CCCCvvVV',0,0,0,0,1,32,100,22),
    'ico-depth-selection' => pack('vvv',0,1,3).pack('CCCCvvVV',64,64,0,0,1,8,100,54).pack('CCCCvvVV',31,17,0,0,1,32,100,154).pack('CCCCvvVV',128,128,0,0,1,16,100,254),
    'ico-depth-tie' => pack('vvv',0,1,2).pack('CCCCvvVV',64,64,0,0,1,32,100,38).pack('CCCCvvVV',31,17,0,0,1,32,100,138),
];
foreach ([false,true] as $bigEndian) {
    foreach ([1,3,4,6,8,9] as $type) {
        $prefix = $bigEndian ? 'MM'.pack('nN',42,8) : 'II'.pack('vV',42,8);
        $entries = $bigEndian ? pack('n',2) : pack('v',2);
        foreach ([256=>31,257=>17] as $tag=>$value) {
            $entry = $bigEndian ? pack('nnN',$tag,$type,1) : pack('vvV',$tag,$type,1);
            $encoded = in_array($type,[1,6]) ? chr($value) : (in_array($type,[3,8]) ? pack($bigEndian ? 'n':'v',$value) : pack($bigEndian ? 'N':'V',$value));
            $entries .= $entry.str_pad($encoded,4,"\0");
        }
        $headers['tiff-'.($bigEndian ? 'big':'little').'-type-'.$type] = $prefix.$entries.str_repeat("\0",4);
    }
}
$headers['tiff-offset-padding'] = 'II'.pack('vV',42,128).str_repeat("\0",120).substr($headers['tiff-little-type-4'],8);
$headers['tiff-exif-tags'] = str_replace(pack('v',256).pack('v',4),pack('v',40962).pack('v',4),str_replace(pack('v',257).pack('v',4),pack('v',40963).pack('v',4),$headers['tiff-little-type-4']));
$headers['tiff-negative-short'] = 'II'.pack('vVv',42,8,2).pack('vvVv',256,8,1,65535)."\0\0".pack('vvVv',257,8,1,65534).str_repeat("\0",6);
$headers['invalid-tiff-zero-width'] = 'II'.pack('vVv',42,8,2).pack('vvVV',256,4,1,0).pack('vvVV',257,4,1,17).str_repeat("\0",4);
$headers['invalid-tiff-empty-directory'] = 'II'.pack('vVvV',42,8,0,0);
$headers['invalid-tiff-large-offset'] = 'II'.pack('vV',42,4294967295);
$headers['invalid-tiff-large-count'] = 'II'.pack('vVv',42,8,65535);
$headers['invalid-ico-no-entries'] = pack('vvv',0,1,0);
$headers['invalid-ico-too-many-entries'] = pack('vvv',0,1,256);
$jpc = "\xff\x4f\xff\x51".pack('nnNNNNNNNNn',41,0,31,17,0,0,31,17,0,0,1)."\x07\x01\x01";
$headers['jpc'] = $jpc;
$headers['jpc-nonzero-origin'] = "\xff\x4f\xff\x51".pack('nnNNNNNNNNn',41,0,31,17,2,3,31,17,0,0,1)."\x07\x01\x01";
$headers['jpc-zero-components'] = substr_replace($jpc,"\0\0",40,2);
$headers['invalid-jpc-too-many-components'] = substr_replace($jpc,pack('n',257),40,2);
$jp2Signature = pack('N',12)."jP  \r\n\x87\n";
$headers['jp2'] = $jp2Signature.pack('N',strlen($jpc)+8).'jp2c'.$jpc;
$headers['jp2-skipped-box'] = $jp2Signature.pack('N',12).'freeabcd'.pack('N',strlen($jpc)+8).'jp2c'.$jpc;
$headers['invalid-jp2-extended-box'] = $jp2Signature.pack('N',1).'jp2c'.pack('NN',0,strlen($jpc)+16).$jpc;
$headers['invalid-jp2-no-codestream'] = $jp2Signature.pack('N',12).'freeabcd';
$headers['iff'] = 'FORM'.pack('N',30).'ILBMBMHD'.pack('N',20).pack('nnnnC',31,17,0,0,8).str_repeat("\0",11);
$headers['iff-pbm-odd-chunk'] = 'FORM'.pack('N',42).'PBM '.'NAME'.pack('N',3).'abc ' . 'BMHD'.pack('N',20).pack('nnnnC',31,17,0,0,1).str_repeat("\0",11);
$headers['invalid-iff-negative-size'] = 'FORM'.pack('N',30).'ILBMBMHD'.pack('N',4294967295).str_repeat("\0",20);
$headers['invalid-iff-zero-bits'] = substr_replace($headers['iff'],"\0",28,1);
$headers['wbmp'] = "\0\0\x1f\x11";
$headers['wbmp-multibyte'] = "\0\0\x81\x00\x90\x00";
$headers['wbmp-extended-header'] = "\0\x80\x80\0\x1f\x11";
$headers['invalid-wbmp-zero-width'] = "\0\0\0\x11";
$headers['invalid-wbmp-too-wide'] = "\0\0\x90\x01\x11";
$headers['invalid-wbmp-too-tall'] = "\0\0\x1f\x90\x01";
$headers['xbm'] = "#define picture_width 31\n#define picture_height 17\n";
$headers['xbm-reordered'] = "/* owned metadata */\n#define a_height +17junk\n#define b_width 0031\n";
$headers['xbm-plain-names'] = "#define width 31\n#define height 17\n";
$headers['xbm-replaced-width'] = "#define a_width 64\n#define a_width 31\n#define a_height 17\n";
$headers['invalid-xbm-carriage-return'] = "#define a_width 31\r#define a_height 17\r";
$headers['invalid-xbm-negative'] = "#define a_width -31\n#define a_height 17\n";
$headers['invalid-xbm-leading-space'] = " #define a_width 31\n #define a_height 17\n";
$headers['invalid-xbm-no-value'] = "#define a_width31\n#define a_height17\n";
$headers['xbm-after-invalid-wbmp'] = "\0".str_repeat("\x80",100)."\0\0\n#define a_width 31\n#define a_height 17\n";
$headers['xbm-define-without-space'] = "#definea_width 31\n#definea_height 17\n";
foreach ([12,13,16,40,56,64,108,124,0,11,65,100,125,4294967295] as $size) {
    $bmp = substr_replace($headers['bmp'],pack('V',$size),14,4);
    if ($size === 12) $bmp = substr_replace($bmp,pack('vv',31,17),18,4);
    $headers[($size >= 12 && ($size <= 64 || in_array($size,[108,124])) ? '' : 'invalid-').'bmp-dib-'.$size] = $bmp;
}
$headers['bmp-negative-width-height'] = substr_replace($headers['bmp'],pack('VV',4294967295,4294967279),18,8);
$headers['psd-alternate-fourth-byte'] = substr_replace($headers['psd'],'X',3,1);
$headers['webp-lossy-without-frame-sync'] = substr_replace($headers['webp-lossy'],"\0\0\0",23,3);
$headers['webp-lossless-without-signature'] = substr_replace($headers['webp-lossless'],"\0",20,1);
$headers['webp-alternate-riff-byte'] = substr_replace($headers['webp-extended'],'X',3,1);
$headers['invalid-webp-unknown-format'] = substr_replace($headers['webp-extended'],'Q',15,1);
$headers['invalid-jpc-with-xbm-tail'] = "\xff\x4f\xff\x52\n".$headers['xbm'];
$headers['invalid-png-with-xbm-tail'] = "\x89PNQ\n".$headers['xbm'];
$headers['invalid-bmp-with-xbm-tail'] = substr_replace($headers['bmp'],pack('V',0),14,4)."\n".$headers['xbm'];
$headers['invalid-riff-with-xbm-tail'] = 'RIFF'.str_repeat("\0",8)."\n".$headers['xbm'];
$headers['xbm-after-unrecognized-jpeg-prefix'] = "\xff\xd8not-a-jpeg\n".$headers['xbm'];
function flashRectangle(int $left, int $right, int $top, int $bottom, int $bits): string {
    $binary = str_pad(decbin($bits),5,'0',STR_PAD_LEFT);
    foreach ([$left,$right,$top,$bottom] as $value) $binary .= str_pad(decbin($value),$bits,'0',STR_PAD_LEFT);
    $binary = str_pad($binary,(int)ceil(strlen($binary)/8)*8,'0');
    return implode('',array_map(fn($byte)=>chr(bindec($byte)),str_split($binary,8)));
}
function storedZlib(string $body): string {
    $length = strlen($body);
    return "\x78\x01\x01".pack('vv',$length,$length^65535).$body.hash('adler32',$body,true);
}
$flashBody = flashRectangle(0,620,0,340,11).implode('',array_map('chr',range(0,127)));
$flashPrefix = chr(9).pack('V',strlen($flashBody)+8);
$headers['swf'] = 'FWS'.$flashPrefix.$flashBody;
$headers['swf-origin'] = 'FWS'.$flashPrefix.flashRectangle(10,630,20,360,11).str_repeat("\0",64);
$headers['swf-fractional-twips'] = 'FWS'.$flashPrefix.flashRectangle(0,639,0,359,11).str_repeat("\0",64);
$headers['swf-zero-bits'] = 'FWS'.$flashPrefix.str_repeat("\0",32);
$headers['swc'] = 'CWS'.$flashPrefix.storedZlib($flashBody);
$headers['swc-trailing-data'] = $headers['swc'].'ignored trailing bytes';
$headers['invalid-swc-checksum'] = substr_replace($headers['swc'],"\0\0\0\0",-4);
$headers['invalid-swc-block-length'] = substr_replace($headers['swc'],"\0\0",13,2);
$headers['invalid-swc-short-input'] = 'CWS'.$flashPrefix.storedZlib(flashRectangle(0,620,0,340,11));
$headers['swc-short-stream-padded'] = 'CWS'.$flashPrefix.str_pad(storedZlib(flashRectangle(0,620,0,340,11)),64,"\0");
$headers['swc-empty-stream-padded'] = 'CWS'.$flashPrefix.str_pad(storedZlib(''),64,"\0");
// Owned fixed-Huffman payload; stored as bytes so fixture generation does not depend on the encoder version.
$headers['swc-fixed-huffman'] = 'CWS'.$flashPrefix.base64_decode('eAGLYPBtYFjFwMDIxMzCysbOwcnFzcPLxy8gKCQsIiomLiEpJS0jKyevoKikrKKqpq6hqaWto6unb2BoZGxiamZuYWllbWNrZ+/g6OTs4urm7uHp5e3j6+cfEBgUHBIaFh4RGRUdExsXn5CYlJySmpaekZmVnZObl19QWFRcUlpWXlFZVV1TW1cPAETeIZA=',true);
// Owned dynamic-Huffman payload; seven-byte RECT followed by the sample sentence repeated 2,048 times.
$headers['swc-dynamic-huffman'] = 'CWS'.chr(9).pack('V',126991).base64_decode('eJzty7ENAiEUANAbhQlcwNZSe1sivyA5wBxEW+dxSgfxvf7dt9tn+27XfORX7JexeqxUaos+6+ipxcolr3xO492jpBIrjlZ7nas+0sztuccp2bZt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27Zt27b9T/sHrL7MxQ==',true);
$headerRows = [];
foreach ($headers as $name=>$content) {
    if (str_starts_with($name, 'webp')) $content = str_pad($content, 32, "\0");
    $sizes = @getimagesizefromstring($content);
    if (!$sizes && !str_starts_with($name,'invalid-')) throw new \RuntimeException('Invalid owned header sample '.$name);
    $headerRows[] = ['name'=>$name,'content'=>base64_encode($content),'width'=>$sizes ? $sizes[0] : null,'height'=>$sizes ? $sizes[1] : null];
    for ($length=0;$length<strlen($content);$length++) {
        $prefix = substr($content,0,$length); $sizes = @getimagesizefromstring($prefix);
        $headerRows[] = ['name'=>$name.'-prefix-'.$length,'content'=>base64_encode($prefix),'width'=>$sizes ? $sizes[0] : null,'height'=>$sizes ? $sizes[1] : null];
    }
}
file_put_contents($argv[2], json_encode(['builders'=>$builder->builders,'builderMessages'=>$builder->messages,'messageAssertions'=>$cases->messageAssertions,'cases'=>$cases->rows,'headers'=>$headerRows], JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
