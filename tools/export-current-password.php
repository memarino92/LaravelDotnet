<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
set_error_handler(static function($severity,$message){throw new \RuntimeException('Unexpected current-password diagnostic: '.$message);});
if(hash_file('sha256',(new \ReflectionClass(\Illuminate\Validation\Rules\CurrentPassword::class))->getFileName())!==hash_file('sha256',$argv[1].'/CurrentPassword.php'))throw new \RuntimeException('Installed current-password builder differs from pinned source.');
function currentDescriptor($value){
    if($value instanceof \Illuminate\Validation\Rules\CurrentPassword)return ['$currentPassword'=>(new \ReflectionProperty($value,'guard'))->getValue($value)];
    if($value instanceof \Illuminate\Validation\ConditionalRules)return ['$when'=>(new \ReflectionProperty($value,'condition'))->getValue($value),'rules'=>currentDescriptor((new \ReflectionProperty($value,'rules'))->getValue($value))];
    if($value instanceof \Illuminate\Validation\NestedRules)return ['$forEach'=>currentDescriptor(((new \ReflectionProperty($value,'callback'))->getValue($value))())];
    return is_array($value)?array_map('LaravelDotnetReference\\currentDescriptor',$value):$value;
}
class CurrentExpectation {
    public ?array $arguments=null;public $result=null;public int $calls=0;
    public function __construct(public string $method){}
    public function with(...$arguments){$this->arguments=$arguments;return $this;}
    public function returns($result){$this->result=$result;return $this;}
}
class CurrentDouble {
    public array $expectations=[];
    public function __construct(public string $role){}
    public function expects($method){$expectation=new CurrentExpectation($method);$this->expectations[]=$expectation;return $expectation;}
    public function instance(){return new CurrentContainer($this);}
    public function __call($method,$arguments){
        foreach($this->expectations as $expectation)if($expectation->method===$method&&$expectation->calls===0&&($expectation->arguments===null||$expectation->arguments===$arguments)){
            $expectation->calls++;CurrentDoubles::$trace[]=['role'=>$this->role,'method'=>$method,'arguments'=>$arguments];return $expectation->result;
        }
        throw new \RuntimeException('Unexpected source dependency call '.$this->role.'::'.$method.' '.json_encode($arguments));
    }
}
class CurrentContainer extends \Illuminate\Container\Container {
    public function __construct(private CurrentDouble $double){}
    public function make($abstract,array $parameters=[]){return $this->double->__call('make',[$abstract]);}
}
class CurrentDoubles {
    public static array $doubles=[],$trace=[];
    public static function for($class,...$options){$role=match($class){\Illuminate\Contracts\Auth\Guard::class=>'guard',\Illuminate\Contracts\Auth\Factory::class=>'auth',\Illuminate\Contracts\Hashing\Hasher::class=>'hash',\Illuminate\Contracts\Auth\Authenticatable::class=>'user',default=>'container'};return self::$doubles[]=new CurrentDouble($role);}
    public static function verify(){foreach(self::$doubles as $double)foreach($double->expectations as $expectation)if($expectation->calls!==1)throw new \RuntimeException('Expected source call was not made: '.$double->role.'::'.$expectation->method);}
    public static function reset(){self::$doubles=[];self::$trace=[];}
}
class CurrentTranslator extends \Illuminate\Translation\Translator {
    public function __construct(){parent::__construct(new \Illuminate\Translation\ArrayLoader,'en');}
    public function allows($method){if($method!=='get')throw new \RuntimeException('Unexpected translator setup.');return $this;}
    public function resolves($callback){return $this;}
    public function get($key,array $replace=[],$locale=null,$fallback=true){return $key;}
}
class CurrentValidator extends RecordingValidator {
    public array $descriptors;
    public function __construct($translator,array $data,array $rules){$this->descriptors=currentDescriptor($rules);parent::__construct($translator,$data,$rules);}
}
class CurrentCases {
    public array $rows=[];public string $method='testValidateCurrentPassword';
    public function getTranslator(){return new CurrentTranslator;}
    public function assertTrue($actual){$this->assertSame(true,$actual);}
    public function assertFalse($actual){$this->assertSame(false,$actual);}
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned current-password assertion failed.');CurrentDoubles::verify();$this->capture();CurrentDoubles::reset();}
    public function capture(){
        $v=RecordingValidator::$last;$auth=[];
        foreach(CurrentDoubles::$doubles as $double)foreach($double->expectations as $expectation){if($double->role==='guard'&&$expectation->method==='guest')$auth['guest']=$expectation->result;if($double->role==='hash'&&$expectation->method==='check')$auth['matches']=$expectation->result;}
        $this->rows[]=['source'=>$this->method,'input'=>$v->originalData,'rules'=>$v->descriptors,'auth'=>$auth,'trace'=>CurrentDoubles::$trace,'valid'=>$v->messages()->isEmpty(),'errors'=>$v->messages()->toArray()];
    }
    public function run($input,$rules,$guest,$matches){
        CurrentDoubles::reset();
        $guard=CurrentDoubles::for(\Illuminate\Contracts\Auth\Guard::class);$auth=CurrentDoubles::for(\Illuminate\Contracts\Auth\Factory::class);$hash=CurrentDoubles::for(\Illuminate\Contracts\Hashing\Hasher::class);$container=CurrentDoubles::for(\Illuminate\Container\Container::class);
        $container->expects('make')->with('auth')->returns($auth);$container->expects('make')->with('hash')->returns($hash);$auth->expects('guard')->returns($guard);$guard->expects('guest')->returns($guest);
        if(!$guest){$user=CurrentDoubles::for(\Illuminate\Contracts\Auth\Authenticatable::class);$guard->expects('user')->returns($user);$user->expects('getAuthPassword')->returns('stored-hash');$hash->expects('check')->returns($matches);}
        $v=new CurrentValidator($this->getTranslator(),$input,$rules);$v->setContainer($container->instance());$v->passes();$this->capture();CurrentDoubles::reset();
    }
}
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');
if(!preg_match('/    public function testValidateCurrentPassword\(\)\s*\{.*?(?=\n    public function)/s',$source,$method))throw new \RuntimeException('Missing original current-password method.');
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\\CurrentDoubles as Double; use Illuminate\\Contracts\\Auth\\Guard; use Illuminate\\Contracts\\Auth\\Factory as AuthFactory; use Illuminate\\Contracts\\Hashing\\Hasher; use Illuminate\\Contracts\\Auth\\Authenticatable; use Illuminate\\Container\\Container; use LaravelDotnetReference\\CurrentValidator as Validator; class OriginalCurrentCases extends CurrentCases {'.$method[0].'}');
$cases=new OriginalCurrentCases;$cases->testValidateCurrentPassword();$originalCount=count($cases->rows);if($originalCount!==4)throw new \RuntimeException('Expected all four original current-password observations.');
$cases->method='currentPasswordGuardAndPresenceMatrix';
foreach([null,'api','api\\",guard','0',''] as $guardName)foreach(['direct','wrapped','conditional','disabled','nested','nullable','bail','raw'] as $mode)foreach(['missing',null,'',' ','foo',false,true,0,42,1.5,[],['value'],['key'=>'value']] as $value)foreach([[true,false],[false,false],[false,true]] as [$guest,$matches]){
    $rule=\Illuminate\Validation\Rule::currentPassword();if($guardName!==null)$rule->guard($guardName);
    $declaration=match($mode){'direct'=>$rule,'wrapped'=>[$rule],'conditional'=>[\Illuminate\Validation\Rule::when(true,[$rule])],'disabled'=>[\Illuminate\Validation\Rule::when(false,[$rule])],'nested'=>\Illuminate\Validation\Rule::forEach(fn()=>[$rule]),'nullable'=>['nullable',$rule],'bail'=>['bail','string',$rule],'raw'=>(string)$rule};
    $input=$value==='missing'?[]:['password'=>$value];$cases->run($input,['password'=>$declaration],$guest,$matches);
}
file_put_contents($argv[2],json_encode(['originalMethod'=>'testValidateCurrentPassword','originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
