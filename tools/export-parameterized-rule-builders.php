<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
set_error_handler(static function($severity,$message){throw new \RuntimeException('Unexpected parameterized-reference diagnostic: '.$message);});
foreach (glob($argv[1].'/*.php') as $file) {
    $name=basename($file);
    if(in_array($name,['ValidationRuleBuilderMethodTest.php','ValidatesAttributes.php'],true))continue;
    $class=match(true){
        $name==='ParameterizedRuleContract.php'=>'Illuminate\\Contracts\\Validation\\ParameterizedRule',
        in_array($name,['ValidationRuleParser.php','Validator.php','Rule.php','ConditionalRules.php','NestedRules.php'],true)=>'Illuminate\\Validation\\'.basename($file,'.php'),
        $name==='FormatsParameters.php'=>'Illuminate\\Validation\\Rules\\Concerns\\FormatsParameters',
        default=>'Illuminate\\Validation\\Rules\\'.basename($file,'.php'),
    };
    if(hash_file('sha256',(new \ReflectionClass($class))->getFileName())!==hash_file('sha256',$file))throw new \RuntimeException('Installed parameterized source differs: '.$name);
}
function parameterDescriptor($value) {
    if($value instanceof \Illuminate\Validation\NestedRules)return ['$forEach'=>parameterDescriptor(((new \ReflectionProperty($value,'callback'))->getValue($value))())];
    if($value instanceof \Illuminate\Validation\ConditionalRules)return ['$when'=>parameterDescriptor((new \ReflectionProperty($value,'rules'))->getValue($value))];
    if($value instanceof \Illuminate\Contracts\Validation\ParameterizedRule||$value instanceof \Illuminate\Validation\Rules\IpAddress||$value instanceof \Illuminate\Validation\Rules\Regex||$value instanceof \Illuminate\Validation\Rules\NotRegex){
        $properties=[];foreach((new \ReflectionObject($value))->getProperties() as $property)$properties[$property->getName()]=parameterDescriptor($property->getValue($value));
        return ['$rule'=>(new \ReflectionClass($value))->getShortName(),'properties'=>$properties];
    }
    return is_array($value)?array_map('LaravelDotnetReference\\parameterDescriptor',$value):$value;
}
class ParameterValidator extends RecordingValidator {
    public array $descriptors;
    public function __construct($translator,array $data,array $rules,array $messages=[],array $attributes=[]){$this->descriptors=parameterDescriptor($rules);parent::__construct($translator,$data,$rules,$messages,$attributes);}
}
class ParameterCases {
    public static ?self $current=null;
    public string $method=''; public array $cases=[],$builders=[],$parses=[];
    public function __construct(){self::$current=$this;}
    public function stringRule($rule){$text=(string)$rule;$this->builder($rule);return $text;}
    public function builder($rule){$row=['source'=>$this->method,'rule'=>parameterDescriptor($rule),'text'=>(string)$rule];if($rule instanceof \Illuminate\Contracts\Validation\ParameterizedRule)$row['array']=$rule->toArray();$this->builders[]=$row;}
    public static function parse($rule){$parsed=\Illuminate\Validation\ValidationRuleParser::parse($rule);self::$current->parses[]=['source'=>self::$current->method,'rule'=>parameterDescriptor($rule),'expected'=>$parsed];return $parsed;}
    public function assertSame($expected,$actual,...$message){if($expected!==$actual)throw new \RuntimeException('Pinned assertion failed '.$this->method.' '.json_encode([$expected,$actual]));if(is_bool($actual))$this->capture();}
    public function assertTrue($actual,...$message){$this->assertSame(true,$actual);}
    public function assertFalse($actual,...$message){$this->assertSame(false,$actual);}
    public function capture(){
        $v=RecordingValidator::$last;if(!$v instanceof ParameterValidator)throw new \RuntimeException('Missing recorded validator.');
        $row=['source'=>$this->method,'input'=>$v->originalData,'rules'=>$v->descriptors,'valid'=>$v->messages()->isEmpty(),'errors'=>$v->messages()->toArray()];
        if($v->messages()->isEmpty())$row['validated']=$v->validated();
        $this->cases[]=$row;
    }
    public function run($input,$rules){$v=new ParameterValidator(new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en'),$input,$rules);$v->passes();$this->capture();}
}
$source=file_get_contents($argv[1].'/ValidationRuleBuilderMethodTest.php');$start=strpos($source,'{',strpos($source,'class ValidationRuleBuilderMethodTest'));$body=substr($source,$start+1,strrpos($source,'}')-$start-1);
$body=preg_replace('/\(string\) (Rule::.*)(?=\);)/','$this->stringRule($1)',$body);
$body=str_replace('ValidationRuleParser::parse(', 'ParameterCases::parse(', $body);
eval('namespace LaravelDotnetReference; use Illuminate\\Translation\\ArrayLoader; use Illuminate\\Translation\\Translator; use Illuminate\\Validation\\Rule; use LaravelDotnetReference\\ParameterValidator as Validator; class OriginalParameterCases extends ParameterCases {'.$body.'}');
$cases=new OriginalParameterCases;
$methods=['testSimpleRuleBuilders','testAdditionalRuleBuilders','testFieldAndKeyParametersAreEscaped','testBooleanRuleValidatesStrictly','testConditionalRuleBuilders','testConditionalRulesValidateEscapedValues','testConditionalRuleParametersArePreservedForWildcardAndNestedRules','testArrayKeyRulesValidateEscapedKeys','testAssociativeRuleParametersAreNormalized','testConditionalRulesPreserveScalarSemantics','testDistinctRulesValidateCombinedOptions','testConfirmedRuleValidatesZeroField'];
foreach($methods as $method){$cases->method=$method;$cases->$method();}
foreach(['testConditionalRuleParametersArePreserved','testConditionalRuleParametersCannotBypassValidation'] as $method){$methods[]=$method;foreach(OriginalParameterCases::conditionalRuleParametersProvider() as $arguments){$cases->method=$method;$cases->$method(...$arguments);}}
preg_match_all('/public function (test\w+)\(/',$source,$allMethods);$expectedMethods=$allMethods[1];$executedMethods=$methods;sort($expectedMethods);sort($executedMethods);if($expectedMethods!==$executedMethods)throw new \RuntimeException('The complete builder test class was not replayed.');
$lists=['excludeWithout','inArrayKeys','missingWith','missingWithAll','presentWith','presentWithAll','prohibits','requiredArrayKeys','requiredWith','requiredWithAll','requiredWithout','requiredWithoutAll'];
$singles=['excludeWith','inArray','prohibitedIfAccepted','prohibitedIfDeclined','requiredIfAccepted','requiredIfDeclined'];
$cases->method='fieldAndKeyBuilderMatrix';
foreach($lists as $method)foreach([['foo','bar'],['foo,bar','"quoted"','foo,bar\\','foo\\",bar'],['field'=>'foo,bar']] as $fields){$cases->builder(\Illuminate\Validation\Rule::$method($fields));$cases->builder(\Illuminate\Validation\Rule::$method(...array_values($fields)));}
foreach($singles as $method)$cases->builder(\Illuminate\Validation\Rule::$method('foo\\",bar'));
foreach([\Illuminate\Validation\Rule::confirmed(),\Illuminate\Validation\Rule::confirmed()->customField('foo\\",bar'),\Illuminate\Validation\Rule::confirmed()->customField('0'),\Illuminate\Validation\Rule::distinct(),\Illuminate\Validation\Rule::distinct()->strict()->ignoreCase()->strict()->ignoreCase(),\Illuminate\Validation\Rule::distinct()->ignoreCase()->strict()] as $rule)$cases->builder($rule);
$cases->method='fieldListValidationMatrix';
foreach($lists as $method)foreach(['foo,bar','"quoted"','foo,bar\\','foo\\",bar',''] as $field){
    $rule=\Illuminate\Validation\Rule::$method([$field]);
    foreach([[],[$field=>'value'],['foo'=>'value','bar'=>'value']] as $input){
        $keyRule=in_array($method,['inArrayKeys','requiredArrayKeys'],true);
        $data=$keyRule?['field'=>$input]:['field'=>'value',...$input];
        foreach([$rule,[$rule],[\Illuminate\Validation\Rule::when(true,[$rule])]] as $rules)$cases->run($data,['field'=>$rules]);
    }
}
$cases->method='conditionalScalarBuilderMatrix';
foreach(['acceptedIf','declinedIf','missingIf','missingUnless','presentIf','presentUnless'] as $method)foreach([true,false,null,1,1.5,0,-1,1.0,10000000000000000,1.0e20,1.0e-7] as $value)$cases->builder(\Illuminate\Validation\Rule::$method('other',$value));
$cases->method='singleFieldValidationMatrix';
foreach($singles as $method)foreach(['foo,bar','foo\\",bar','0',''] as $field)foreach([[],[$field=>true],[$field=>false],[$field=>'yes'],[$field=>'no'],[$field=>['value','other']]] as $input)foreach([true,false,'value',null] as $value){
    $rule=\Illuminate\Validation\Rule::$method($field);
    foreach([$rule,[$rule],[\Illuminate\Validation\Rule::when(true,[$rule])]] as $rules)$cases->run(['field'=>$value,...$input],['field'=>$rules]);
}
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'builders'=>$cases->builders,'parses'=>$cases->parses,'cases'=>$cases->cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
