<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
// Load only the pinned Access sources needed by this replay, with the existing locked support/contracts runtime.
foreach(['HandlesAuthorization','Response','AuthorizationException','Gate'] as $file)require $argv[1].'/'.$file.'.php';
if(hash_file('sha256',(new \ReflectionClass(\Illuminate\Validation\Rules\Can::class))->getFileName())!==hash_file('sha256',$argv[1].'/Can.php'))throw new \RuntimeException('Installed Can rule differs from pinned source.');
function canValue($value){
    if($value instanceof \Illuminate\Validation\Rules\Can)return ['$can'=>(new \ReflectionProperty($value,'ability'))->getValue($value),'arguments'=>canValue((new \ReflectionProperty($value,'arguments'))->getValue($value))];
    if($value instanceof \Symfony\Component\HttpFoundation\File\UploadedFile)return ['$file'=>true,'name'=>$value->getClientOriginalName(),'length'=>$value->getSize()];
    if($value instanceof \Illuminate\Support\Stringable)return ['$stringable'=>(string)$value];
    if($value instanceof \DateTimeInterface)return ['$date'=>$value->format('Y-m-d\TH:i:s.uP')];
    if($value instanceof \stdClass)return ['$object'=>true];
    if(is_float($value))return is_finite($value)?['$float'=>$value]:['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
    return is_array($value)?array_map('LaravelDotnetReference\\canValue',$value):$value;
}
function resolve($abstract){return \Illuminate\Container\Container::getInstance()->make($abstract);}
class NativeCanCases
{
    protected $container,$user,$router;
    public string $method='';public array $rows=[],$trace=[],$configuration=[];
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned Can equality failed '.$this->method);}
    public function assertEquals($expected,$actual){if($expected!=$actual)throw new \RuntimeException('Pinned Can comparison failed '.$this->method);}
    public function assertInstanceOf($type,$value){if(!$value instanceof $type)throw new \RuntimeException('Pinned Can type assertion failed '.$this->method);}
    public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Pinned Can validation assertion failed '.$this->method);$this->capture();}
    protected function observe($gate){$gate->after(function(?object $user,$ability,$result,$arguments){$this->trace[]=['ability'=>$ability,'result'=>$result,'arguments'=>canValue(array_values($arguments))];});}
    protected function capture(){
        $v=RecordingValidator::$last;
        $this->rows[]=['source'=>$this->method,'configuration'=>$this->configuration,'input'=>canValue($v->originalData),'rules'=>canValue($v->originalRules),'customMessages'=>$v->originalMessages,'attributes'=>$v->originalAttributes,'trace'=>$this->trace,'valid'=>$v->messages()->isEmpty(),'messages'=>$v->messages()->all(),'errorMap'=>$v->messages()->toArray()];
    }
    public function scenario($input,$rules,$configuration,$messages=[],$attributes=[]){
        $this->configuration=$configuration;$this->trace=[];
        $container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);
        $gate=new \Illuminate\Auth\Access\Gate($container,fn()=>$configuration['guest']?null:new \stdClass);
        if($configuration['defined']){
            if($configuration['allowGuests'])$gate->define('check',fn(?object $user,...$arguments)=>$configuration['allowed']);
            else $gate->define('check',fn($user,...$arguments)=>$configuration['allowed']);
        }
        $this->observe($gate);$container->instance(\Illuminate\Contracts\Auth\Access\Gate::class,$gate);
        \Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($container);
        $v=new RecordingValidator(new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en'),$input,$rules,$messages,$attributes);$v->passes();$this->capture();
    }
}
$source=file_get_contents($argv[1].'/ValidationRuleCanTest.php');
preg_match_all('/    (?:public|protected) function (\w+)\([^\n]*?\)(?::[^\n]*)?\s*\{.*?(?=\n    (?:(?:public|protected) function|\/\*\*)|\n\})/s',$source,$methods);
preg_match_all('/    (?:public|protected) function (\w+)\(/',$source,$allMethods);if($methods[1]!==$allMethods[1])throw new \RuntimeException('Not every Can test method was extracted.');
eval('namespace LaravelDotnetReference; use Illuminate\Auth\Access\Gate; use Illuminate\Container\Container; use Illuminate\Contracts\Auth\Access\Gate as GateContract; use Illuminate\Support\Facades\Facade; use Illuminate\Translation\ArrayLoader; use Illuminate\Translation\Translator; use Illuminate\Validation\Rules\Can; use Illuminate\Validation\ValidationServiceProvider; use LaravelDotnetReference\RecordingValidator as Validator; use stdClass; class ReplayNativeCan extends NativeCanCases {'.implode("\n",$methods[0]).' public function replay($method){$this->method=$method;$this->setUp();$this->configuration=["guest"=>false,"allowGuests"=>false,"defined"=>$method!=="testCustomMessageUsingDotNotationAndFqcnWorks","allowed"=>$method==="testValidationPasses"];$this->observe($this->gate());try{$this->$method();}finally{$this->tearDown();}} }');
$cases=new ReplayNativeCan;foreach($methods[1] as $method)if(str_starts_with($method,'test')){$cases->trace=[];$cases->replay($method);}
$originalCount=count($cases->rows);
$path=$argv[1].'/can-upload.txt';file_put_contents($path,'abc');$upload=new \Symfony\Component\HttpFoundation\File\UploadedFile($path,'photo.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],['0'],['1'],[0],[1],[1.5],[false],[true],[[]],[['id'=>1]],[$upload],[new \stdClass],[new \Illuminate\Support\Stringable('0')],[new \DateTimeImmutable('2024-01-01')]];
$arguments=[[],[null,false,0,'0','',[],'kept'],['App\\Models\\Company',new \stdClass],[$upload,['literal.dot'=>'value']]];
$cases->method='nativeCanValuesAndGuards';
foreach([false,true] as $guest)foreach([false,true] as $allowGuests)foreach(['allow','deny','unknown'] as $mode)foreach($arguments as $args){
    $configuration=['guest'=>$guest,'allowGuests'=>$allowGuests,'defined'=>$mode!=='unknown','allowed'=>$mode==='allow'];
    foreach($states as $state)foreach(['plain','nullable','sometimes','bail','required'] as $guard){$input=[];if(count($state))$input['value']=$state[0];$rule=new \Illuminate\Validation\Rules\Can('check',$args);$cases->scenario($input,['value'=>$guard==='plain'?[$rule]:[$guard,$rule]],$configuration);}
    $rule=new \Illuminate\Validation\Rules\Can('check',$args);
    $cases->scenario(['rows'=>[['value'=>$upload],['value'=>null],[],['value'=>['literal.dot'=>$upload]]]],['rows.*.value'=>[$rule]],$configuration,['rows.*.value.can'=>'Denied :attribute.'],['rows.*.value'=>'Subject :position']);
    $cases->scenario(['rows'=>[['value'=>$upload],['value'=>'1']]],['rows.*.value'=>[$rule]],$configuration,['rows.*.value.can'=>'Short :attribute.','rows.*.value.Illuminate\\Validation\\Rules\\Can'=>'Class :attribute.']);
    foreach(['array','numeric'] as $type)$cases->scenario(['value'=>$upload],['value'=>[$type,$rule]],$configuration,['value.can'=>'Short :attribute.']);
}
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
