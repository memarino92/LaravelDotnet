<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
require $argv[1].'/Enums.php';
if(hash_file('sha256',(new \ReflectionClass(\Illuminate\Validation\Rules\ArrayKeys::class))->getFileName())!==hash_file('sha256',$argv[1].'/ArrayKeys.php'))throw new \RuntimeException('Installed array-key builder differs from pinned source.');
class ArrayKeyText
{
    public $observer=null;
    public function __construct(public string $text,public bool $toggle=false){}
    public function __toString(){$text=$this->text;if($this->observer)($this->observer)($text);if($this->toggle)$this->text=$text==='key_1'?'key_2':'key_1';return $text;}
}
function arrayKeyValue($value,?\SplObjectStorage $ids=null){
    if($value instanceof \Illuminate\Validation\Rules\ArrayKeys)return ['$arrayKeys'=>arrayKeyValue((new \ReflectionProperty($value,'keys'))->getValue($value),$ids)];
    if($value instanceof ArrayKeyText)return ['$keyText'=>$value->text,'toggle'=>$value->toggle,'id'=>$ids&&isset($ids[$value])?$ids[$value]:'text0'];
    if($value instanceof \UnitEnum)return ['$keyEnum'=>(new \ReflectionClass($value))->getShortName(),'case'=>$value->name];
    if($value instanceof \Symfony\Component\HttpFoundation\File\UploadedFile)return ['$file'=>true,'name'=>$value->getClientOriginalName(),'length'=>$value->getSize()];
    if($value instanceof \DateTimeInterface)return ['$date'=>$value->format('Y-m-d\TH:i:s.uP')];
    if($value instanceof \stdClass)return ['$object'=>true];
    if(is_float($value))return is_finite($value)?['$float'=>$value]:['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
    return is_array($value)?array_map(fn($item)=>arrayKeyValue($item,$ids),$value):$value;
}
function arrayKeyMessages($value){
    $hash=(new \ReflectionProperty(\Illuminate\Validation\Validator::class,'placeholderHash'))->getValue();
    if(is_string($value))return str_replace(['__dot__'.$hash,'__asterisk__'.$hash],['__dot__{placeholder}','__asterisk__{placeholder}'],$value);
    return is_array($value)?array_map('LaravelDotnetReference\\arrayKeyMessages',$value):$value;
}
class ArrayKeyObservation
{
    public \SplObjectStorage $ids;private array $restore=[];
    public function __construct($rules,$observe){
        $this->ids=new \SplObjectStorage;
        $scan=function($value)use(&$scan,$observe){
            if($value instanceof \Illuminate\Validation\Rules\ArrayKeys){$scan((new \ReflectionProperty($value,'keys'))->getValue($value));return;}
            if(is_array($value)){foreach($value as $item)$scan($item);return;}
            if($value instanceof ArrayKeyText&&!isset($this->ids[$value])){$id='text'.count($this->ids);$this->ids[$value]=$id;$this->restore[]=[$value,$value->observer];$value->observer=fn($text)=>$observe(['id'=>$id,'text'=>$text]);}
        };$scan($rules);
    }
    public function close(){foreach($this->restore as [$value,$observer])$value->observer=$observer;}
}
class ArrayKeyValidator extends RecordingValidator
{
    public array $descriptors=[],$trace=[];
    public function __construct($translator,array $data,array $rules,array $messages=[],array $attributes=[]){
        $observation=new ArrayKeyObservation($rules,function($event){$this->trace[]=$event;});$this->descriptors=arrayKeyValue($rules,$observation->ids);
        try{parent::__construct($translator,$data,$rules,$messages,$attributes);}finally{$observation->close();}
    }
}
class ArrayKeyCases
{
    public string $method='';public array $rows=[],$strings=[],$outputs=[];public ?\Throwable $expectedException=null;
    public function stringCase($rule){
        $trace=[];$observation=new ArrayKeyObservation($rule,function($event)use(&$trace){$trace[]=$event;});$descriptor=arrayKeyValue($rule,$observation->ids);
        try{$text=(string)$rule;}finally{$observation->close();}
        $this->strings[]=['source'=>$this->method,'rule'=>$descriptor,'expected'=>$text,'trace'=>$trace];return $text;
    }
    public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Pinned array-key assertion failed '.$this->method);$this->capture();}
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned array-key equality failed '.$this->method);}
    public function expectExceptionObject($exception){$this->expectedException=$exception;}
    protected function capture(){
        $v=RecordingValidator::$last;$templates=[];foreach(['array_keys','array','list','required','file'] as $name)$templates[$name]=$v->getTranslator()->get('validation.'.$name);
        $this->rows[]=['source'=>$this->method,'input'=>arrayKeyValue($v->originalData),'rules'=>$v->descriptors,'trace'=>$v->trace,'templates'=>$templates,'customMessages'=>$v->originalMessages,'attributes'=>$v->originalAttributes,'valid'=>$v->messages()->isEmpty(),'messages'=>arrayKeyMessages($v->messages()->all()),'errorMap'=>arrayKeyMessages($v->messages()->toArray()),'failed'=>$v->failed()];
    }
    public function replay($method){
        $this->method=$method;$this->expectedException=null;
        try{$this->$method();}
        catch(\InvalidArgumentException $error){if(!$this->expectedException||get_class($error)!==get_class($this->expectedException)||$error->getMessage()!==$this->expectedException->getMessage())throw $error;$v=RecordingValidator::$last;$this->rows[]=['source'=>$this->method,'input'=>arrayKeyValue($v->originalData),'rules'=>$v->descriptors,'trace'=>$v->trace,'argumentError'=>$error->getMessage()];$this->expectedException=null;}
        if($this->expectedException)throw new \RuntimeException('Expected pinned array-key exception was not raised.');
    }
    public function run($input,$rules,$messages=[],$attributes=[]){
        $v=(new \ReflectionClass(ArrayKeyValidator::class))->newInstanceWithoutConstructor();
        try{$v->__construct(new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en'),$input,$rules,$messages,$attributes);$v->passes();$this->capture();}
        catch(\Error $error){$this->rows[]=['source'=>$this->method,'input'=>arrayKeyValue($input),'rules'=>$v->descriptors,'trace'=>$v->trace,'runtimeError'=>['class'=>get_class($error),'message'=>$error->getMessage()]];}
    }
    public function output($input,$rules,$prune){
        $v=new ArrayKeyValidator(new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en'),$input,$rules);$v->excludeUnvalidatedArrayKeys=$prune;
        try{$result=['expected'=>arrayKeyValue($v->validated())];}catch(\Illuminate\Validation\ValidationException $error){$result=['errors'=>$error->errors()];}
        $this->outputs[]=['input'=>arrayKeyValue($input),'rules'=>$v->descriptors,'prune'=>$prune,...$result];
    }
}
$source=file_get_contents($argv[1].'/ValidationArrayKeysRuleTest.php');$start=strpos($source,'{',strpos($source,'class ValidationArrayKeysRuleTest'));$body=substr($source,$start+1,strrpos($source,'}')-$start-1);
$body=str_replace('(string) $rule','$this->stringCase($rule)',$body);$body=preg_replace('/\(string\) (Rule::arrayKeys\([^()\n]*\))/','$this->stringCase($1)',$body);
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\ArrayKeyValidator as Validator; use Illuminate\Tests\Validation\Fixtures\ArrayKeys; use Illuminate\Tests\Validation\Fixtures\ArrayKeysBacked; use Illuminate\Translation\ArrayLoader; use Illuminate\Translation\Translator; use Illuminate\Validation\Rule; use InvalidArgumentException; class ReplayArrayKeyBuilder extends ArrayKeyCases {'.$body.'}');
$cases=new ReplayArrayKeyBuilder;foreach(get_class_methods($cases) as $method)if(str_starts_with($method,'test'))$cases->replay($method);
$originalCount=count($cases->rows);$originalStrings=count($cases->strings);
$path=$argv[1].'/array-key-upload.txt';file_put_contents($path,'abc');$upload=new \Symfony\Component\HttpFoundation\File\UploadedFile($path,'photo.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],['text'],[0],[1],[false],[[]],[['key_1'=>$upload]],[['key_2'=>'x']],[['key_1'=>'x','key_3'=>'y']],[['x','y']],[[''=>'x']],[['red|blue'=>'x']],[['a,b'=>'x']],[['literal.dot'=>'x','literal*star'=>'y']],[['key_1'=>'x',':values'=>'y',':attribute'=>'z']],[$upload],[new \stdClass]];
$sets=[[],['key_1'],['key_1','key_2'],[0,1],[null,false,true],['red|blue','a,b','a"b'],['first'=>'key_1','second'=>'key_2'],[1.5,NAN,INF],[[]],[new ArrayKeyText('key_1')]];
$diagnostics=[];set_error_handler(function($severity,$message)use(&$diagnostics){if(!(error_reporting()&$severity))return false;if($severity===E_WARNING&&$message==='Array to string conversion'){$diagnostics[$message]=($diagnostics[$message]??0)+1;return true;}throw new \ErrorException($message,0,$severity);});
$cases->method='arrayKeyBuilderNativeMatrix';
foreach($sets as $keys){$cases->stringCase(new \Illuminate\Validation\Rules\ArrayKeys($keys));foreach($states as $state)foreach(['plain','nullable','sometimes','bail','array','list','required'] as $guard){$input=[];if(count($state))$input['value']=$state[0];$rule=new \Illuminate\Validation\Rules\ArrayKeys($keys);$cases->run($input,['value'=>$guard==='plain'?[$rule]:[$guard,$rule]],['array_keys'=>':attribute rejects :unexpected; accepts :values.']);}}
$cases->method='arrayKeyBuilderMutablePreparation';
foreach([false,true] as $toggle){$text=new ArrayKeyText('key_1',$toggle);$rule=new \Illuminate\Validation\Rules\ArrayKeys([$text]);$cases->run(['one'=>['key_1'=>$upload],'rows'=>[['value'=>['key_1'=>$upload]],['value'=>['key_2'=>'x']],['value'=>['key_1'=>'x']]]],['one'=>[$rule],'rows.*.value'=>[$rule]],['array_keys'=>':attribute :values :unexpected'],['rows.*.value'=>'Group :position']);}
$cases->method='arrayKeyBuilderConversionFailures';foreach([new \stdClass,new \DateTimeImmutable('2024-01-01')] as $value)$cases->run([],['value'=>[new \Illuminate\Validation\Rules\ArrayKeys([$value])]]);
$cases->method='arrayKeyBuilderValidatedOutput';foreach([false,true] as $prune)foreach([false,true] as $array)foreach([['key_1'],['key_1','key_2']] as $keys){$rule=new \Illuminate\Validation\Rules\ArrayKeys($keys);$cases->output(['value'=>['key_1'=>$upload,'key_2'=>'extra']],['value'=>$array?['array',$rule]:[$rule],'value.key_1'=>'file'],$prune);}
restore_error_handler();
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'originalStrings'=>$originalStrings,'referenceDiagnostics'=>$diagnostics,'strings'=>$cases->strings,'cases'=>$cases->rows,'outputs'=>$cases->outputs],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
