<?php

namespace LaravelDotnetReference;

use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;
use Symfony\Component\HttpFoundation\File\File;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';

class FilePresenceCases
{
    public string $method = '';
    public array $rows = [], $messages = [];
    public function getIlluminateArrayTranslator() { return new Translator(new ArrayLoader,'en'); }
    public function assertTrue($actual) { $this->record($actual,true); }
    public function assertFalse($actual) { $this->record($actual,false); }
    public function assertSame($expected,$actual) {
        if ($expected !== $actual) throw new \RuntimeException('Pinned presence message failed in '.$this->method);
        $this->messages[] = ['source'=>$this->method,'message'=>$actual];
    }
    public function matrix(array $input,string $rule): void {
        $v = new RecordingValidator($this->getIlluminateArrayTranslator(),$input,['upload'=>$rule]);
        $actual=$v->passes(); $this->record($actual,$actual);
    }
    public function scenario(array $input,array $rules,array $attributes,array $messages): void {
        $v=new RecordingValidator($this->getIlluminateArrayTranslator(),$input,$rules,$messages,$attributes);
        $actual=$v->passes(); $this->record($actual,$actual);
        $this->rows[array_key_last($this->rows)]['attributes']=$attributes;
        $this->rows[array_key_last($this->rows)]['customMessages']=$messages;
    }
    private function record(bool $actual,bool $expected): void {
        if ($actual !== $expected) throw new \RuntimeException('Pinned presence assertion failed in '.$this->method);
        $v=RecordingValidator::$last;
        $convert = function($value) use (&$convert) {
            if ($value instanceof File) return $value->getPath() === '' ? ['$emptyPathFile'=>true] : ['$file'=>true,'name'=>$value instanceof UploadedFile ? $value->getClientOriginalName() : $value->getFilename(),'length'=>$value instanceof UploadedFile ? $value->getSize() : 1];
            if ($value instanceof \Countable && !is_array($value)) return ['$countable'=>count($value)];
            return is_array($value) ? array_map($convert,$value) : $value;
        };
        $templates=[];
        foreach (['required','present','filled','missing','prohibited','file'] as $rule) $templates[$rule]=$v->getTranslator()->get('validation.'.$rule);
        $this->rows[]=['source'=>$this->method,'input'=>$convert($v->originalData),'rules'=>$v->originalRules,
            'valid'=>RecordingValidator::$operation==='passes' ? $expected : !$expected,'messages'=>$v->messages()->all(),'templates'=>$templates];
    }
}
$methods=['testValidateFilled','testValidatePresent','testValidateMissing','testProhibited'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php'); $body='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use Countable; use Symfony\Component\HttpFoundation\File\File; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayFilePresenceCases extends FilePresenceCases {'.$body.'}');
$cases=new ReplayFilePresenceCases;
foreach ($methods as $method) { $cases->method=$method; $cases->$method(); }
$originalCount=count($cases->rows);
$path=$argv[1].'/presence-upload.txt'; file_put_contents($path,'');
$empty=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$unnamed=new UploadedFile($path,'',null,UPLOAD_ERR_OK,true);
$other=$argv[1].'/presence-nonempty.txt'; file_put_contents($other,'x');
$nonempty=new UploadedFile($other,'file.txt',null,UPLOAD_ERR_OK,true);
$values=[null,'',' ',"\0\t\v", "\u{00a0}",[],['x'=>null],[null],false,true,0,'0',1,$empty,$unnamed,$nonempty];
$rules=['present','filled','missing','prohibited','present|file','filled|file','missing|file','prohibited|file',
    'nullable|present|file','nullable|filled|file','nullable|missing|file','nullable|prohibited|file',
    'bail|present|file','bail|filled|file','bail|missing|file','bail|prohibited|file',
    'file|present','file|filled','file|missing','file|prohibited',
    'sometimes|present|file','sometimes|filled|file','sometimes|missing|file','sometimes|prohibited|file',
    'missing|prohibited|filled|present|file','prohibited|required|file'];
$cases->method='nativeFilePresenceMatrix';
foreach ($values as $value) foreach ($rules as $rule) $cases->matrix(['upload'=>$value],$rule);
foreach ($rules as $rule) $cases->matrix([],$rule);
$cases->method='explicitAndWildcardPresenceOrder';
$cases->scenario(['uploads'=>[[],['file'=>$empty]],'profile.photo'=>$empty],['uploads.*.file'=>'present|file','profile\\.photo'=>'prohibited'],
    ['uploads.*.file'=>'Upload :position'],['present'=>':attribute must exist.','prohibited'=>'The :attribute field is prohibited.']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages,
    'adaptations'=>['The constructed Symfony empty-path File is represented by a null upload; IFormFile denotes an actual upload, including selected zero-byte files.']],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
