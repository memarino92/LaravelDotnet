<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
require $argv[1].'/Enums.php';
foreach([\Illuminate\Validation\Rules\ArrayRule::class=>'ArrayRule.php',\Illuminate\Validation\ValidationRuleParser::class=>'ValidationRuleParser.php'] as $class=>$file){
    if(hash_file('sha256',(new \ReflectionClass($class))->getFileName())!==hash_file('sha256',$argv[1].'/'.$file))throw new \RuntimeException('Installed array builder differs from pinned '.$file);
}
function arrayBuilderValue($value){
    if($value instanceof \Illuminate\Validation\Rules\ArrayRule)return ['$arrayBuilder'=>true,'keys'=>arrayBuilderValue((new \ReflectionProperty($value,'keys'))->getValue($value)),'constraints'=>(new \ReflectionProperty($value,'constraints'))->getValue($value)];
    if($value instanceof \UnitEnum)return ['$keyEnum'=>(new \ReflectionClass($value))->getShortName(),'case'=>$value->name];
    if($value instanceof \Symfony\Component\HttpFoundation\File\UploadedFile)return ['$file'=>true,'name'=>$value->getClientOriginalName(),'length'=>$value->getSize()];
    if($value instanceof \Illuminate\Support\Stringable)return ['$stringable'=>(string)$value];
    if($value instanceof \stdClass)return ['$object'=>true];
    if(is_float($value))return is_finite($value)?['$float'=>$value]:['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
    return is_array($value)?array_map('LaravelDotnetReference\\arrayBuilderValue',$value):$value;
}
class ArrayBuilderCases
{
    public string $method=''; public array $rows=[],$strings=[],$outputs=[];
    public function stringCase($rule){$this->strings[]=['source'=>$this->method,'rule'=>arrayBuilderValue($rule),'expected'=>(string)$rule];return (string)$rule;}
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned array string assertion failed '.$this->method);}
    public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Pinned array validation assertion failed '.$this->method);$this->capture();}
    private function capture(){
        $v=RecordingValidator::$last;$v->passes();
        $this->rows[]=['source'=>$this->method,'input'=>arrayBuilderValue($v->originalData),'rules'=>arrayBuilderValue($v->originalRules),'valid'=>$v->messages()->isEmpty(),'messages'=>$v->messages()->all(),'errorMap'=>$v->messages()->toArray()];
    }
    private function validator($input,$rules){return new RecordingValidator(new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en'),$input,$rules);}
    public function run($input,$rules){
        try{$this->validator($input,$rules);$this->capture();}
        catch(\TypeError $error){$this->rows[]=['source'=>$this->method,'input'=>arrayBuilderValue($input),'rules'=>arrayBuilderValue($rules),'runtimeError'=>['class'=>get_class($error),'message'=>$error->getMessage()]];}
    }
    public function output($input,$rules,$prune){
        $v=$this->validator($input,$rules);$v->excludeUnvalidatedArrayKeys=$prune;
        try{$result=['expected'=>arrayBuilderValue($v->validated())];}catch(\Illuminate\Validation\ValidationException $error){$result=['errors'=>$error->errors()];}
        $this->outputs[]=['source'=>$this->method,'input'=>arrayBuilderValue($input),'rules'=>arrayBuilderValue($rules),'prune'=>$prune,...$result];
    }
}
$source=file_get_contents($argv[1].'/ValidationArrayRuleTest.php');
preg_match_all('/    public function (\w+)\(\)\s*\{.*?(?=\n    public function|\n\})/s',$source,$methods);
preg_match_all('/    public function (\w+)\(/',$source,$allMethods);
if($methods[1]!==$allMethods[1])throw new \RuntimeException('Not every pinned array builder test was extracted.');
$body=str_replace('(string) $rule','$this->stringCase($rule)',implode("\n",$methods[0]));
$body=preg_replace('/\(string\) (Rule::array\([^()\n]*\)(?:->\w+\([^()\n]*\))*)/','$this->stringCase($1)',$body);
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; use Illuminate\Tests\Validation\Fixtures\ArrayKeys; use Illuminate\Tests\Validation\Fixtures\ArrayKeysBacked; use Illuminate\Translation\ArrayLoader; use Illuminate\Translation\Translator; use Illuminate\Validation\Rule; class ReplayArrayBuilder extends ArrayBuilderCases {'.$body.'}');
$cases=new ReplayArrayBuilder;foreach($methods[1] as $method){$cases->method=$method;$cases->$method();}
$originalCount=count($cases->rows);$originalStrings=count($cases->strings);
$path=$argv[1].'/array-builder-upload.txt';file_put_contents($path,'abc');$upload=new \Symfony\Component\HttpFoundation\File\UploadedFile($path,'photo.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],['hello'],[1],[1.5],[false],[[]],[['key_1'=>'x']],[['key_2'=>'x']],[['key_1'=>'x','key_2'=>'y']],[['key_1'=>[],'key_2'=>$upload]],[['x']],[['x','y']],[['x','y','z']],[[''=>'x']],[['a,b'=>'x']],[['foo|nullable'=>'x']],[$upload],[new \stdClass]];
$keys=[[],['key_1'],['key_1','key_2'],[1,2,3],[null,false,true],['foo|nullable'],['a,b','a"b'],['first'=>'key_1','second'=>'key_2'],[new \Illuminate\Support\Stringable('key_1')],[[]]];
set_error_handler(fn($severity,$message)=>$severity===E_WARNING&&$message==='Array to string conversion');
foreach($keys as $list)foreach(['plain','min','max','between','size','repeat'] as $bound){
    $rule=new \Illuminate\Validation\Rules\ArrayRule($list);
    match($bound){'min'=>$rule->min(1),'max'=>$rule->max(1),'between'=>$rule->between(1,2),'size'=>$rule->exactly(2),'repeat'=>$rule->min(1)->min(1)->max(2),default=>$rule};
    $cases->method='arrayBuilderNativeMatrix';$cases->stringCase($rule);
    foreach($states as $state)foreach(['plain','nullable','sometimes','bail'] as $guard){$input=[];if(count($state))$input['value']=$state[0];$cases->run($input,['value'=>$guard==='plain'?[$rule]:[$guard,$rule]]);}
    $cases->run(['rows'=>[['value'=>['key_1'=>$upload]],['value'=>[]],[]]],['rows.*.value'=>[$rule]]);
}
$cases->method='arrayBuilderValidatedOutput';
foreach([false,true] as $prune)foreach([[],['key_1'],['key_1','key_2']] as $keys){
    $rule=new \Illuminate\Validation\Rules\ArrayRule($keys);
    foreach([[],['key_1'=>$upload],['key_1'=>$upload,'key_2'=>'kept']] as $value){
        $cases->output(['value'=>$value],['value'=>[$rule],'value.key_1'=>'sometimes|file'],$prune);
        $cases->output(['rows'=>[['value'=>$value],['value'=>[]]]],['rows.*.value'=>[$rule],'rows.*.value.key_1'=>'sometimes|file'],$prune);
    }
}
restore_error_handler();
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'originalStrings'=>$originalStrings,'strings'=>$cases->strings,'cases'=>$cases->rows,'outputs'=>$cases->outputs],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
