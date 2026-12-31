<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
set_error_handler(static function($severity,$message){throw new \RuntimeException('Unexpected scalar-factory diagnostic: '.$message);});
foreach (glob($argv[1].'/*.php') as $file) {
    $name=basename($file);
    if(in_array($name,['ValidationRuleBuilderMethodTest.php','ValidatesAttributes.php'],true))continue;
    $class=match(true){
        $name==='ParameterizedRuleContract.php'=>'Illuminate\\Contracts\\Validation\\ParameterizedRule',
        in_array($name,['ValidationRuleParser.php','Validator.php','Rule.php','ConditionalRules.php','NestedRules.php'],true)=>'Illuminate\\Validation\\'.basename($file,'.php'),
        $name==='FormatsParameters.php'=>'Illuminate\\Validation\\Rules\\Concerns\\FormatsParameters',
        default=>'Illuminate\\Validation\\Rules\\'.basename($file,'.php'),
    };
    if(hash_file('sha256',(new \ReflectionClass($class))->getFileName())!==hash_file('sha256',$file))throw new \RuntimeException('Installed scalar-factory source differs: '.$name);
}
class ObservedScalarRule {
    public object $rule; public array $calls=[];
    public function __construct(public string $kind,public array $arguments=[]){$this->rule=\Illuminate\Validation\Rule::$kind(...$arguments);}
    public function __call($method,$arguments){$this->calls[]=[$method,$arguments];$this->rule->$method(...$arguments);return $this;}
    public function __toString(){return (string)$this->rule;}
}
function scalarFactoryDescriptor($value){
    if($value instanceof ObservedScalarRule)return ['$scalarFactory'=>$value->kind,'arguments'=>$value->arguments,'calls'=>$value->calls];
    if($value instanceof \Illuminate\Validation\ConditionalRules)return ['$when'=>scalarFactoryDescriptor((new \ReflectionProperty($value,'rules'))->getValue($value))];
    if($value instanceof \Illuminate\Validation\NestedRules)return ['$forEach'=>scalarFactoryDescriptor(((new \ReflectionProperty($value,'callback'))->getValue($value))())];
    return is_array($value)?array_map('LaravelDotnetReference\\scalarFactoryDescriptor',$value):$value;
}
function unwrapScalarRules($value){
    if($value instanceof ObservedScalarRule)return $value->rule;
    if($value instanceof \Illuminate\Validation\ConditionalRules)return new \Illuminate\Validation\ConditionalRules(true,unwrapScalarRules((new \ReflectionProperty($value,'rules'))->getValue($value)));
    if($value instanceof \Illuminate\Validation\NestedRules){$callback=(new \ReflectionProperty($value,'callback'))->getValue($value);return \Illuminate\Validation\Rule::forEach(fn()=>unwrapScalarRules($callback()));}
    return is_array($value)?array_map('LaravelDotnetReference\\unwrapScalarRules',$value):$value;
}
class ScalarFactoryValidator extends RecordingValidator {
    public array $descriptors;
    public function __construct($translator,array $data,array $rules){$this->descriptors=scalarFactoryDescriptor($rules);parent::__construct($translator,$data,unwrapScalarRules($rules));}
}
class ScalarFactory {
    public static function __callStatic($method,$arguments){
        $result=\Illuminate\Validation\Rule::$method(...$arguments);
        if(is_string($result)){ScalarFactoryCases::$current->factories[]=['source'=>ScalarFactoryCases::$current->method,'method'=>$method,'arguments'=>$arguments,'expected'=>$result];return $result;}
        return new ObservedScalarRule($method,$arguments);
    }
}
class ScalarFactoryCases {
    public static ?self $current=null;
    public string $method='';public array $factories=[],$builders=[],$cases=[],$errors=[];
    public function __construct(){self::$current=$this;}
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned scalar factory assertion failed '.$this->method);if(is_bool($actual))$this->capture();}
    public function assertTrue($actual){$this->assertSame(true,$actual);}
    public function capture(){
        $v=RecordingValidator::$last;$row=['source'=>$this->method,'input'=>$v->originalData,'rules'=>$v->descriptors,'valid'=>$v->messages()->isEmpty(),'errors'=>$v->messages()->toArray()];
        if($v->messages()->isEmpty())$row['validated']=$v->validated();$this->cases[]=$row;
    }
    public function builder(ObservedScalarRule $rule){$row=['rule'=>scalarFactoryDescriptor($rule),'text'=>(string)$rule];if($rule->rule instanceof \Illuminate\Contracts\Validation\ParameterizedRule)$row['array']=$rule->rule->toArray();$this->builders[]=$row;}
    public function run($input,$rules){$v=new ScalarFactoryValidator(new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en'),$input,$rules);$v->passes();$this->capture();}
}
$source=file_get_contents($argv[1].'/ValidationRuleBuilderMethodTest.php');$start=strpos($source,'{',strpos($source,'class ValidationRuleBuilderMethodTest'));$body=substr($source,$start+1,strrpos($source,'}')-$start-1);
eval('namespace LaravelDotnetReference; use Illuminate\\Translation\\ArrayLoader; use Illuminate\\Translation\\Translator; use LaravelDotnetReference\\ScalarFactory as Rule; use LaravelDotnetReference\\ScalarFactoryValidator as Validator; class OriginalScalarFactoryCases extends ScalarFactoryCases {'.$body.'}');
$cases=new OriginalScalarFactoryCases;$methods=['testSimpleRuleBuilders','testBooleanRuleValidatesStrictly'];
foreach($methods as $method){$cases->method=$method;$cases->$method();}
$rules=[];
foreach([null,4,6] as $version){$rule=new ObservedScalarRule('ip');if($version!==null)$rule->version($version);$rules[]=$rule;}
foreach([null,0,1,2,3,4,5,6,7,8,'nil','max','4','bad',9,-1,''] as $version){$rule=new ObservedScalarRule('uuid');if($version!==null)$rule->version($version);$rules[]=$rule;}
foreach([null,[],['http'],['https'],['http','https'],['ftp'],['http,https'],['http\\",https'],['HTTP']] as $protocols){$rule=new ObservedScalarRule('url');if($protocols!==null)$rule->protocols($protocols);$rules[]=$rule;}
foreach([[],[null],[[]],[['ALL']],[["America"]],[["all_with_bc"]],[["per_country","US"]],[["per_country","gb"]],[["region"=>"PER_COUNTRY","country"=>"CA"]]] as $arguments)$rules[]=new ObservedScalarRule('timezone',$arguments);
foreach(['regex','notRegex'] as $kind)foreach(['/^(foo|bar)$/i','/^foo,bar$/','{^\\p{L}+$}u','~^(?<word>foo)\\k<word>$~','/^foo:bar$/'] as $pattern)$rules[]=new ObservedScalarRule($kind,[$pattern]);
foreach($rules as $rule)$cases->builder($rule);
$values=[null,true,false,0,1,4,1.5,'','foo','FOO','bar','foo,bar','foo:bar','foofoo','127.0.0.1','::1','2001:db8::1','256.0.0.1','https://example.com/path','http://example.com','ftp://example.com','http,https://example.com','00000000-0000-0000-0000-000000000000','ffffffff-ffff-ffff-ffff-ffffffffffff','550e8400-e29b-41d4-a716-446655440000','01890f0f-1234-7123-8123-123456789abc','Europe/London','America/New_York','America/Toronto','US/Eastern','UTC',['foo'],['key'=>'value']];
$cases->method='scalarFactoryValidationMatrix';
foreach($rules as $rule)foreach($values as $value)foreach(['direct','wrapped','conditional','nested'] as $mode){
    $declaration=match($mode){'direct'=>$rule,'wrapped'=>[$rule],'conditional'=>[\Illuminate\Validation\Rule::when(true,[$rule])],'nested'=>\Illuminate\Validation\Rule::forEach(fn()=>[$rule])};
    $cases->run(['items'=>[$value]],['items.*'=>$declaration]);
}
$cases->method='strictBooleanConditionalInteraction';
foreach([false,true] as $strict)foreach([true,false,0,1,'0','1','true','false',null] as $value){$boolean=\Illuminate\Validation\Rule::boolean($strict);$cases->run(['flag'=>$value,'terms'=>false],['flag'=>[$boolean],'terms'=>['accepted_if:flag,true']]);}
foreach([0,1,5,7,-1] as $version){$rule=new ObservedScalarRule('ip');try{$rule->version($version);throw new \RuntimeException('Expected invalid IP version.');}catch(\InvalidArgumentException $error){$cases->errors[]=['rule'=>scalarFactoryDescriptor($rule),'message'=>$error->getMessage()];}}
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'factories'=>$cases->factories,'builders'=>$cases->builders,'builderErrors'=>$cases->errors,'cases'=>$cases->cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
