<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
if(hash_file('sha256',(new \ReflectionClass(\Illuminate\Validation\Rules\Dimensions::class))->getFileName())!==hash_file('sha256',$argv[1].'/Dimensions.php'))throw new \RuntimeException('Installed dimensions rule differs from pinned source.');
class DimensionText
{
    public $observer=null;
    public function __construct(public string $text,public bool $toggle=false){}
    public function __toString(){$text=$this->text;if($this->observer)($this->observer)($text);if($this->toggle)$this->text=$text==='3'?'4':'3';return $text;}
}
enum DimensionEnum {case invalid;}
function dimensionValue($value,?\SplObjectStorage $ids=null){
    if($value instanceof \Illuminate\Validation\Rules\Dimensions)return ['$dimensions'=>dimensionValue((new \ReflectionProperty($value,'constraints'))->getValue($value),$ids)];
    if($value instanceof DimensionText)return ['$dimensionText'=>$value->text,'toggle'=>$value->toggle,'id'=>$ids&&isset($ids[$value])?$ids[$value]:'text0'];
    if($value instanceof \Symfony\Component\HttpFoundation\File\UploadedFile)return ['$file'=>true,'name'=>$value->getClientOriginalName(),'content'=>base64_encode(file_get_contents($value->getRealPath()))];
    if($value instanceof \DateTimeInterface)return ['$date'=>$value->format('Y-m-d\TH:i:s.uP')];
    if($value instanceof \UnitEnum)return ['$dimensionEnum'=>true];
    if($value instanceof \stdClass)return ['$object'=>true];
    if(is_float($value))return is_finite($value)?['$float'=>$value]:['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
    return is_array($value)?array_map(fn($item)=>dimensionValue($item,$ids),$value):$value;
}
class DimensionObservation
{
    public \SplObjectStorage $ids;private array $restore=[];
    public function __construct($rules,$observe){
        $this->ids=new \SplObjectStorage;
        $scan=function($value)use(&$scan,$observe){
            if($value instanceof \Illuminate\Validation\Rules\Dimensions){$scan((new \ReflectionProperty($value,'constraints'))->getValue($value));return;}
            if(is_array($value)){foreach($value as $item)$scan($item);return;}
            if($value instanceof DimensionText&&!isset($this->ids[$value])){$id='text'.count($this->ids);$this->ids[$value]=$id;$this->restore[]=[$value,$value->observer];$value->observer=fn($text)=>$observe(['id'=>$id,'text'=>$text]);}
        };$scan($rules);
    }
    public function close(){foreach($this->restore as [$value,$observer])$value->observer=$observer;}
}
class NativeDimensionValidator extends RecordingValidator
{
    public array $descriptors=[],$trace=[];
    public function __construct($translator,array $data,array $rules,array $messages=[],array $attributes=[]){
        $observation=new DimensionObservation($rules,function($event){$this->trace[]=$event;});$this->descriptors=dimensionValue($rules,$observation->ids);
        try{parent::__construct($translator,$data,$rules,$messages,$attributes);}finally{$observation->close();}
    }
}
class DimensionFakeUpload {public static function fake(){return new \stdClass;}}
class NativeDimensionCases
{
    public string $method='';public array $rows=[],$strings=[];
    public function stringCase($rule){
        $trace=[];$observation=new DimensionObservation($rule,function($event)use(&$trace){$trace[]=$event;});$descriptor=dimensionValue($rule,$observation->ids);
        try{$text=(string)$rule;}finally{$observation->close();}
        $this->strings[]=['source'=>$this->method,'rule'=>$descriptor,'expected'=>$text,'trace'=>$trace];return $text;
    }
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned dimension assertion failed '.$this->method);if($this->method==='testGeneratesTheCorrectValidationMessages')$this->capture();}
    private function capture(){
        $v=RecordingValidator::$last;
        $this->rows[]=['source'=>$this->method,'input'=>dimensionValue($v->originalData),'rules'=>$v->descriptors,'trace'=>$v->trace,'customMessages'=>$v->originalMessages,'attributes'=>$v->originalAttributes,'valid'=>$v->messages()->isEmpty(),'messages'=>$v->messages()->all(),'errorMap'=>$v->messages()->toArray()];
    }
    public function run($input,$rules,$messages=[],$attributes=[]){
        $v=(new \ReflectionClass(NativeDimensionValidator::class))->newInstanceWithoutConstructor();
        $phase='prepare';
        try{$v->__construct(new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en'),$input,$rules,$messages,$attributes);$phase='validate';$v->passes();$this->capture();}
        catch(\Error $error){$this->rows[]=['source'=>$this->method,'input'=>dimensionValue($input),'rules'=>$v->descriptors,'trace'=>$v->trace,'runtimeError'=>['phase'=>$phase,'class'=>get_class($error),'message'=>$error->getMessage()]];}
    }
}
$source=file_get_contents($argv[1].'/ValidationDimensionsRuleTest.php');$start=strpos($source,'{',strpos($source,'class ValidationDimensionsRuleTest'));$body=substr($source,$start+1,strrpos($source,'}')-$start-1);
$body=str_replace('(string) $rule','$this->stringCase($rule)',$body);
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\DimensionFakeUpload as UploadedFile; use Illuminate\Translation\ArrayLoader; use Illuminate\Translation\Translator; use Illuminate\Validation\Rule; use Illuminate\Validation\Rules\Dimensions; use LaravelDotnetReference\NativeDimensionValidator as Validator; class ReplayNativeDimensions extends NativeDimensionCases {'.$body.'}');
$cases=new ReplayNativeDimensions;foreach(get_class_methods($cases) as $method)if(str_starts_with($method,'test')){$cases->method=$method;$cases->$method();}
$originalCount=count($cases->rows);$originalStrings=count($cases->strings);
$image=file_get_contents($argv[1].'/image.png');$uploads=[];
foreach([[3,2],[4,2],[1,1]] as [$width,$height]){$path=$argv[1].'/dimension-'.$width.'x'.$height.'.png';file_put_contents($path,substr_replace($image,pack('NN',$width,$height),16,8));$uploads[]=new \Symfony\Component\HttpFoundation\File\UploadedFile($path,'image.png',null,UPLOAD_ERR_OK,true);}
$svgPath=$argv[1].'/dimension.svg';file_put_contents($svgPath,'<svg xmlns="http://www.w3.org/2000/svg" width="3" height="2"></svg>');$svg=new \Symfony\Component\HttpFoundation\File\UploadedFile($svgPath,'image.svg',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],[1],[false],[[]],[$uploads[0]],[$uploads[1]],[$uploads[2]],[$svg],[new \stdClass]];
$sets=[[],['width'=>3],['height'=>2],['width'=>3,'height'=>2],['min_width'=>3,'max_height'=>2],['ratio'=>'3/2'],['min_ratio'=>0.5,'max_ratio'=>1.5],['width'=>null],['width'=>false],['width'=>true],['width'=>3.0],['width'=>1e14],['width'=>NAN],['ratio'=>'1.5,unknown=2'],['width'=>'3|nullable'],['width'=>[]],['width'=>'a"b'],['ratio'=>'3/2','unknown'=>'x,y'],['height'=>2,'width'=>3,'max_width'=>4],['ratio'=>null],['ratio'=>false],['ratio'=>true],['min_ratio'=>null],['max_ratio'=>false],['ratio'=>[]],['width'=>INF],['min_width'=>-0.0],['unknown'=>'x\ny']];
$diagnostics=[];
set_error_handler(function($severity,$message)use(&$diagnostics){
    if(!(error_reporting()&$severity))return false;
    if($severity===E_WARNING&&$message==='Array to string conversion'||$severity===E_DEPRECATED&&in_array($message,['explode(): Passing null to parameter #2 ($string) of type string is deprecated','str_replace(): Passing null to parameter #2 ($replace) of type array|string is deprecated'],true)){$diagnostics[$message]=($diagnostics[$message]??0)+1;return true;}
    throw new \ErrorException($message,0,$severity);
});
$cases->method='nativeDimensionBuilderValues';
foreach($sets as $constraints){$cases->stringCase(new \Illuminate\Validation\Rules\Dimensions($constraints));foreach($states as $state)foreach(['plain','nullable','sometimes','bail','image','svg'] as $guard){$input=[];if(count($state))$input['value']=$state[0];$rule=new \Illuminate\Validation\Rules\Dimensions($constraints);$rules=$guard==='plain'?[$rule]:[$guard==='svg'?'image:allow_svg':$guard,$rule];$cases->run($input,['value'=>$rules]);}}
$cases->method='nativeDimensionMutablePreparation';
foreach([false,true] as $toggle){$text=new DimensionText('3',$toggle);$rule=(new \Illuminate\Validation\Rules\Dimensions)->width($text);$cases->run(['one'=>$uploads[0],'rows'=>[['value'=>$uploads[0]],['value'=>$uploads[1]],['value'=>$uploads[0]]]],['one'=>[$rule],'rows.*.value'=>[$rule]],['dimensions'=>'Dimensions :attribute width=:width.'],['rows.*.value'=>'Image :position']);}
$cases->method='nativeDimensionConversionFailures';
foreach([new \stdClass,new \DateTimeImmutable('2024-01-01'),DimensionEnum::invalid] as $parameter)$cases->run([],['value'=>[(new \Illuminate\Validation\Rules\Dimensions)->width($parameter)]]);
restore_error_handler();
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'originalStrings'=>$originalStrings,'referenceDiagnostics'=>$diagnostics,'strings'=>$cases->strings,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
