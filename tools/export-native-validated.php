<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeValidatedCases extends FilePresenceCases
{
    public function getIlluminateArrayTranslator() {
        $loader=new \Illuminate\Translation\ArrayLoader;
        $loader->addMessages('en','validation',require $GLOBALS['argv'][1].'/validation.php');
        return new \Illuminate\Translation\Translator($loader,'en');
    }
    public function assertEquals($expected,$actual) {
        if($expected!=$actual)throw new \RuntimeException('Pinned validated assertion failed in '.$this->method);
        $v=RecordingValidator::$last;
        $this->rows[]=['source'=>$this->method,'input'=>$this->convert($v->originalData),'rules'=>$v->originalRules,'expected'=>$this->convert($actual),'prune'=>$v->excludeUnvalidatedArrayKeys];
    }
    protected function convert($value) {
        if($value instanceof Stringable)return ['$stringable'=>(string)$value];
        if($value instanceof \DateTimeInterface)return ['$date'=>$value->format('Y-m-d\\TH:i:s.uP')];
        if(is_float($value)&&!is_finite($value))return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
        return parent::convert($value);
    }
    public function output(array $input,array $rules,bool $prune) {
        $copy=function($value)use(&$copy){return is_array($value)?array_map($copy,$value):(is_object($value)?clone $value:$value);};
        $input=$copy($input);
        $v=new RecordingValidator($this->getIlluminateArrayTranslator(),$input,$rules);$v->excludeUnvalidatedArrayKeys=$prune;
        try{$actual=$v->validated();$this->assertEquals($actual,$actual);}
        catch(\Illuminate\Validation\ValidationException $error){$this->rows[]=['source'=>$this->method,'input'=>$this->convert($input),'rules'=>$rules,'errors'=>$error->errors(),'prune'=>$prune];}
    }
}
$methods=['testValidateReturnsValidatedData','testValidateReturnsValidatedDataNestedRules','testValidateReturnsValidatedDataNestedChildRules','testValidateReturnsValidatedDataNestedArrayRules','testValidateAndValidatedData'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$declarations='';
foreach($methods as $method){
    if(!preg_match('/    public function '.preg_quote($method,'/').'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match))throw new \RuntimeException('Missing pinned method '.$method);
    $declarations.=$match[0]."\n";
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeValidated extends NativeValidatedCases {'.$declarations.'}');
$cases=new ReplayNativeValidated;
foreach($methods as $method){$cases->method=$method;$cases->$method();}$originalCount=count($cases->rows);
$path=$argv[1].'/validated-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'photo.png',null,UPLOAD_ERR_OK,true);
// A selected upload followed by an absent child rule makes Laravel's Arr::set create a
// dynamic property on that upload while assembling its result. Capture that known PHP
// deprecation only; cloning each matrix input prevents cross-case object mutations.
set_error_handler(function($severity,$message){return $severity===E_DEPRECATED&&str_contains($message,'Creation of dynamic property Symfony\\Component\\HttpFoundation\\File\\UploadedFile::$name is deprecated');});
$cases->method='nativeValidatedSelectionAndPruning';
$inputs=[[],['x'=>null,'secret'=>'private'],['x'=>'foo','secret'=>'private'],['x'=>12,'secret'=>'private'],['x'=>[]],['x'=>['name'=>'foo','secret'=>'private']],['x'=>[['name'=>'foo','secret'=>'private'],['name'=>'bar','secret'=>'private']]],['x'=>['name'=>$file,'secret'=>'private']],['x'=>$file],['x'=>new Stringable('foo')],['x'=>new \DateTimeImmutable('2024-02-29T12:34:56Z')],['x'=>NAN],['x'=>INF]];
$rulesets=[[],['x'=>''],['x'=>'nullable'],['x'=>'present'],['x'=>'required'],['x'=>'string'],['x'=>'array'],['x'=>'list'],['x'=>'array:name'],['x.name'=>'nullable'],['x'=>'array','x.name'=>'nullable'],['x'=>'array:name','x.name'=>'nullable'],['x'=>'list','x.*.name'=>'required'],['x.*.name'=>'nullable'],['x'=>'Array','x.name'=>'nullable']];
foreach($inputs as $input)foreach($rulesets as $rules)foreach([false,true] as $prune)$cases->output($input,$rules,$prune);
$cases->method='nativeValidatedLiteralKeysAndNulls';
foreach([false,true] as $prune){
    $cases->output(['profile.photo'=>$file,'profile'=>['photo'=>'nested','other'=>'private'],'nil'=>null],['profile\\.photo'=>'file','profile.photo'=>'string','nil'=>'nullable'],$prune);
    $cases->output(['rows'=>[2=>['value'=>$file,'other'=>'private'],5=>['value'=>null]]],['rows'=>'array','rows.*.value'=>'nullable'],$prune);
    $cases->output(['parent'=>['child'=>['name'=>'foo','extra'=>'private'],'extra'=>'private']],['parent'=>'array','parent.child'=>'array','parent.child.name'=>'string'],$prune);
}
restore_error_handler();
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
