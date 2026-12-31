<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
require $argv[1].'/Enums.php';
set_error_handler(static function($severity,$message){throw new \RuntimeException('Unexpected rule-factory diagnostic: '.$message);});
foreach(['Contains','DoesntContain'] as $name)if(hash_file('sha256',(new \ReflectionClass('Illuminate\\Validation\\Rules\\'.$name))->getFileName())!==hash_file('sha256',$argv[1].'/'.$name.'.php'))throw new \RuntimeException('Installed content builder differs from pinned source.');
foreach(['Rule','ValidationRuleParser','ValidationData','NestedRules','ConditionalRules'] as $name)if(hash_file('sha256',(new \ReflectionClass('Illuminate\\Validation\\'.$name))->getFileName())!==hash_file('sha256',$argv[1].'/'.$name.'.php'))throw new \RuntimeException('Installed rule compiler differs from pinned source.');
function factoryValue($value){
    if($value instanceof \Illuminate\Validation\Rules\Contains||$value instanceof \Illuminate\Validation\Rules\DoesntContain)return ['$content'=>$value instanceof \Illuminate\Validation\Rules\Contains?'contains':'doesntContain','values'=>factoryValue((new \ReflectionProperty($value,'values'))->getValue($value))];
    if($value instanceof \Illuminate\Contracts\Validation\ParameterizedRule)return ['$parameter'=>factoryValue($value->toArray())];
    if($value instanceof \UnitEnum)return ['$enum'=>(new \ReflectionClass($value))->getShortName(),'case'=>$value->name];
    if($value instanceof \stdClass)return ['$object'=>true];
    if($value instanceof \Stringable)return ['$stringable'=>(string)$value];
    if(is_float($value))return ['$float'=>$value];
    return is_array($value)?array_map('LaravelDotnetReference\\factoryValue',$value):$value;
}
class ContentFactoryValidator extends RecordingValidator {
    public array $descriptors;
    public function __construct($translator,array $data,array $rules){$this->descriptors=factoryValue($rules);parent::__construct($translator,$data,$rules);}
}
class ContentFactoryCases {
    public string $method='';public array $rows=[],$strings=[];
    public function stringCase($rule){$text=(string)$rule;$this->strings[]=['source'=>$this->method,'rule'=>factoryValue($rule),'expected'=>$text];return $text;}
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned content factory assertion failed '.$this->method);if(is_bool($actual))$this->capture();}
    public function assertTrue($actual){$this->assertSame(true,$actual);}
    public function capture(){
        $v=RecordingValidator::$last;$row=['source'=>$this->method,'input'=>factoryValue($v->originalData),'rules'=>$v->descriptors,'valid'=>$v->messages()->isEmpty(),'errors'=>$v->messages()->toArray()];if($v->messages()->isEmpty())$row['validated']=factoryValue($v->validated());$this->rows[]=$row;
    }
    public function run($input,$rules){$v=new ContentFactoryValidator(new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en'),$input,$rules);$v->passes();$this->capture();}
}
$originalMethods=[];
foreach(['ValidationRuleContainsTest','ValidationRuleDoesntContainTest'] as $name){
    $source=file_get_contents($argv[1].'/'.$name.'.php');$start=strpos($source,'{',strpos($source,'class '.$name));$body=substr($source,$start+1,strrpos($source,'}')-$start-1);$body=str_replace('(string) $rule','$this->stringCase($rule)',$body);
    eval('namespace LaravelDotnetReference; use Illuminate\\Tests\\Validation\\Fixtures\\ArrayKeys; use Illuminate\\Tests\\Validation\\Fixtures\\ArrayKeysBacked; use Illuminate\\Translation\\ArrayLoader; use Illuminate\\Translation\\Translator; use Illuminate\\Validation\\Rule; use LaravelDotnetReference\\ContentFactoryValidator as Validator; use PHPUnit\\Framework\\Attributes\\TestWith; class Replay'.$name.' extends ContentFactoryCases {'.$body.'}');
    $class='LaravelDotnetReference\\Replay'.$name;$instance=new $class;
    foreach((new \ReflectionClass($class))->getMethods(\ReflectionMethod::IS_PUBLIC) as $method)if(str_starts_with($method->getName(),'test')){
        $instance->method=$name.'::'.$method->getName();$originalMethods[]=$instance->method;$attributes=$method->getAttributes('PHPUnit\\Framework\\Attributes\\TestWith');
        if($attributes)foreach($attributes as $attribute)$method->invokeArgs($instance,$attribute->getArguments()[0]);else $method->invoke($instance);
    }
    $rows=array_merge($rows??[],$instance->rows);$strings=array_merge($strings??[],$instance->strings);
}
$matrix=new ContentFactoryCases;$matrix->method='contentFactoryEscapingAndPresenceMatrix';
foreach(['contains','doesntContain'] as $kind)foreach([[],[null],['foo'],['foo','bar'],[1,true,false,null],['a,b'],['foo,bar\\'],['foo\\",bar'],['foo|bar'],['"quoted"']] as $choices)foreach(['missing',null,'','foo',[],['foo'],['bar'],['foo','bar'],['a,b'],['foo,bar\\'],['foo\\",bar'],['foo|bar'],['"quoted"'],[1,true,false,null],['key'=>'foo']] as $value)foreach(['direct','wrapped','nullable','sometimes','bail','array'] as $guard){
    $rule=\Illuminate\Validation\Rule::$kind($choices);$rules=match($guard){'direct'=>$rule,'wrapped'=>[$rule],default=>[$guard,$rule]};$matrix->run($value==='missing'?[]:['value'=>$value],['value'=>$rules]);
}
$rows=array_merge($rows,$matrix->rows);
$compileCases=[];$compileTrace=[];
function compilationRules($value){
    if(is_array($value)&&isset($value['$when']))return \Illuminate\Validation\Rule::when($value['$when']==='always'||($value['$when']==='enabled'&&($GLOBALS['compileData']['enabled']??false)),compilationRules($value['rules']),compilationRules($value['otherwise']??[]));
    if(is_array($value)&&isset($value['$forEach'])){$definition=$value['$forEach'];return \Illuminate\Validation\Rule::forEach(function($value,$attribute,$data,$context)use($definition){$GLOBALS['compileTrace'][]=factoryValue(['value'=>$value,'attribute'=>$attribute,'data'=>$data,'context'=>$context]);return compilationRules($definition);});}
    if(is_array($value)&&isset($value['$acceptedIf']))return \Illuminate\Validation\Rule::acceptedIf(...$value['$acceptedIf']);
    return is_array($value)?array_map('LaravelDotnetReference\\compilationRules',$value):$value;
}
$definitions=[['required','string'],['name'=>['required','string'],'tags.*'=>['distinct']],['$when'=>'enabled','rules'=>['required'],'otherwise'=>['nullable']],['$forEach'=>['required','string']],['name'=>['$forEach'=>['required']]],['$acceptedIf'=>['mode','foo\\",bar']]];
foreach(['item','items.*','items.*.value','0.*','contact\\.secret'] as $attribute)foreach([[],['enabled'=>true,'mode'=>'foo\\",bar','items.0.value'=>'one','items.1.value'=>'one','items.0.name'=>'first','item.name'=>'sample','item.tags.0'=>'red','item.tags.1'=>'red'],['enabled'=>false,'items.3.value'=>null,'items.5.value'=>'five','0.0'=>'zero','contact.secret'=>'literal']] as $data)foreach($definitions as $definition){
    $GLOBALS['compileData']=$data;$GLOBALS['compileTrace']=[];$plan=\Illuminate\Validation\Rule::compile($attribute,compilationRules($definition),$data);$compileCases[]=['attribute'=>$attribute,'definition'=>$definition,'data'=>$data,'rules'=>factoryValue($plan->rules),'implicitAttributes'=>$plan->implicitAttributes,'trace'=>$GLOBALS['compileTrace']];
}
preg_match_all('/public static function (\w+)\(/',file_get_contents($argv[1].'/Rule.php'),$methods);
file_put_contents($argv[2],json_encode(['factoryMethods'=>$methods[1],'originalContentMethods'=>$originalMethods,'strings'=>$strings,'cases'=>$rows,'compilation'=>$compileCases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
