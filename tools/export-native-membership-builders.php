<?php

namespace LaravelDotnetReference;

use Illuminate\Validation\Rules\In;
use Illuminate\Validation\Rules\NotIn;
use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
require $argv[1].'/Enums.php';
require $argv[1].'/Values.php';
class MutableMembershipText
{
    public $observer=null;
    public function __construct(public string $text,public bool $toggle=false){}
    public function __toString(){ $text=$this->text;if($this->observer)($this->observer)($text);if($this->toggle)$this->text=$text==='foo'?'bar':'foo';return $text; }
}
function membershipValue($value,?\SplObjectStorage $objects=null){
    if($value instanceof In||$value instanceof NotIn){$values=(new \ReflectionProperty($value,'values'))->getValue($value);return ['$membership'=>$value instanceof In?'in':'not_in','values'=>membershipValue($values,$objects)];}
    if($value instanceof MutableMembershipText){$id=$objects&&isset($objects[$value])?$objects[$value]:'text0';return ['$choiceText'=>$value->text,'id'=>$id];}
    if($value instanceof \UnitEnum)return ['$enum'=>(new \ReflectionClass($value))->getShortName(),'case'=>$value->name];
    if($value instanceof Stringable)return ['$stringable'=>(string)$value];
    if($value instanceof \stdClass)return ['$object'=>true];
    if($value instanceof \DateTimeInterface)return ['$date'=>$value->format('Y-m-d\\TH:i:s.uP')];
    if(is_float($value))return is_finite($value)?['$float'=>$value]:['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
    if($value instanceof UploadedFile)return ['$file'=>true,'name'=>$value->getClientOriginalName(),'length'=>$value->getSize()];
    return is_array($value)?array_map(fn($item)=>membershipValue($item,$objects),$value):$value;
}
class NativeMembershipBuilderValidator extends RecordingValidator
{
    public array $declarationRules=[],$parameterTrace=[];
    public function __construct($translator,array $data,array $rules,array $messages=[],array $attributes=[]){
        $objects=new \SplObjectStorage;$restore=[];
        $scan=function($value)use(&$scan,$objects,&$restore){
            if($value instanceof In||$value instanceof NotIn){$scan((new \ReflectionProperty($value,'values'))->getValue($value));return;}
            if(is_array($value)){foreach($value as $item)$scan($item);return;}
            if($value instanceof MutableMembershipText&&!isset($objects[$value])){$id='text'.count($objects);$objects[$value]=$id;$restore[]=[$value,$value->observer];$value->observer=function($text)use($id){$this->parameterTrace[]=['id'=>$id,'text'=>$text];};}
        };
        $scan($rules);$this->declarationRules=membershipValue($rules,$objects);
        try{parent::__construct($translator,$data,$rules,$messages,$attributes);}
        finally{foreach($restore as [$value,$observer])$value->observer=$observer;}
    }
}
class NativeMembershipBuilderCases extends FilePresenceCases
{
    public array $strings=[];
    public function stringCase($rule){$descriptor=membershipValue($rule);$text=(string)$rule;$this->strings[]=['source'=>$this->method,'rule'=>$descriptor,'expected'=>$text];return $text;}
    public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Pinned membership builder assertion failed '.$this->method);$this->capture();}
    public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Pinned membership builder assertion failed '.$this->method);$this->capture();}
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned membership builder equality failed '.$this->method);if(is_bool($actual))$this->capture();}
    private function capture(){
        $v=RecordingValidator::$last;
        $this->rows[]=['source'=>$this->method,'input'=>membershipValue($v->originalData),'rules'=>$v->declarationRules,'trace'=>$v->parameterTrace,'valid'=>$v->messages()->isEmpty(),'messages'=>$v->messages()->all(),'errorMap'=>$v->messages()->toArray()];
    }
    public function run(array $input,array $rules){
        $v=(new \ReflectionClass(NativeMembershipBuilderValidator::class))->newInstanceWithoutConstructor();
        try{$v->__construct($this->getIlluminateArrayTranslator(),$input,$rules);$actual=$v->passes();if($actual)$this->assertTrue($actual);else $this->assertFalse($actual);}
        catch(\Error $error){$this->rows[]=['source'=>$this->method,'input'=>membershipValue($input),'rules'=>$v->declarationRules,'trace'=>$v->parameterTrace,'runtimeError'=>['class'=>get_class($error),'message'=>$error->getMessage()]];}
    }
}
$allRows=[];$allStrings=[];
foreach(['ValidationInRuleTest.php','ValidationNotInRuleTest.php'] as $file){
 $source=file_get_contents($argv[1].'/'.$file);$class=pathinfo($file,PATHINFO_FILENAME);preg_match_all('/    public (?:static )?function (\w+)\(/',$source,$names);$declarations='';
 foreach($names[1] as $method){if(!preg_match('/    public (?:static )?function '.preg_quote($method,'/').'\(.*?\)\s*(?::\s*\w+)?\s*\{.*?(?=\n    (?:(?:public|protected) (?:static )?function|#\[)|\n\})/s',$source,$match))throw new \RuntimeException('Missing pinned membership builder method '.$method);$declarations.=str_replace('(string) $rule','$this->stringCase($rule)',$match[0])."\n";}
 eval('namespace LaravelDotnetReference; use LaravelDotnetReference\NativeMembershipBuilderValidator as Validator; use Illuminate\Translation\ArrayLoader; use Illuminate\Translation\Translator; use Illuminate\Validation\Rule; use Illuminate\Validation\Rules\In; use Illuminate\Validation\Rules\NotIn; use Illuminate\Tests\Validation\Fixtures\Values; use Illuminate\Tests\Validation\Fixtures\StringStatus; use Illuminate\Tests\Validation\Fixtures\IntegerStatus; use Illuminate\Tests\Validation\Fixtures\PureEnum; class '.$class.' extends NativeMembershipBuilderCases {'.$declarations.'}');
 $name=__NAMESPACE__.'\\'.$class;$cases=new $name;
 foreach($names[1] as $method){if(!str_starts_with($method,'test'))continue;$cases->method=$class.'::'.$method;
  if($method==='testInRuleIsNotLoosyBypassed'){preg_match_all('/#\[TestWith\((.*?)\)\]/s',$source,$attributes);foreach($attributes[1] as $arguments)$cases->$method(...eval('return '.$arguments.';'));}
  elseif($method==='testNotInRuleRejectsNumericallyEqualValues')foreach($name::numericallyEqualValuesProvider() as $row)$cases->$method(...$row);
  elseif($method==='testNotInRuleAcceptsValuesThatAreNotListed')foreach($name::differentValuesProvider() as $row)$cases->$method(...$row);
  else $cases->$method();
 }
 $allRows=[...$allRows,...$cases->rows];$allStrings=[...$allStrings,...$cases->strings];
}
$originalCount=count($allRows);$originalStrings=count($allStrings);$cases=new NativeMembershipBuilderCases;$cases->rows=$allRows;$cases->strings=$allStrings;
$path=$argv[1].'/membership-builder-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'photo.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],['foo'],['bar'],['red|blue'],['a,b'],['a"b'],['1'],['01'],['1.0'],[0],[1],[false],[true],[1.5],[NAN],[INF],[[]],[['foo','bar']],[['foo',[]]],[$file],[new Stringable('foo')]];
$sets=[[],['foo','bar'],['red|blue','a,b','a"b'],[null,false,true,0,1],[1.5,1e14,NAN,INF,-INF],[[]],['1','2'],['first'=>'draft','second'=>'published']];
set_error_handler(function($severity,$message){return $severity===E_WARNING&&$message==='Array to string conversion';});
$cases->method='nativeMembershipBuilderRenderingAndValidation';
foreach([In::class,NotIn::class] as $type)foreach($sets as $values){$cases->stringCase(new $type($values));foreach($states as $state)foreach(['plain','array','nullable','sometimes','bail'] as $guard){$rule=new $type($values);$input=[];if(count($state))$input['value']=$state[0];$rules=$guard==='plain'?[$rule]:[$guard,$rule];$cases->run($input,['value'=>$rules]);}}
$cases->method='nativeMembershipBuilderMutablePreparation';
foreach([In::class,NotIn::class] as $type)foreach([false,true] as $toggle){$text=new MutableMembershipText('foo',$toggle);$rule=new $type([$text]);$cases->run(['one'=>'foo','rows'=>[['value'=>'foo'],['value'=>'bar'],['value'=>'foo']]],['one'=>[$rule],'rows.*.value'=>[$rule]]);}
$cases->method='nativeMembershipBuilderConversionErrors';
foreach([In::class,NotIn::class] as $type){foreach([new \stdClass,new \DateTimeImmutable('2024-01-01'),\Illuminate\Tests\Validation\Fixtures\StringStatus::done] as $value)$cases->run(['value'=>$value],['value'=>[new $type(['foo'])]]);foreach([new \stdClass,new \DateTimeImmutable('2024-01-01')] as $value)$cases->run(['value'=>'foo'],['value'=>[new $type([$value])]]);}
restore_error_handler();
foreach($cases->rows as &$row){$row['templates']=[];foreach(['in','not_in','array','required','numeric','integer'] as $name)$row['templates'][$name]='validation.'.$name;}unset($row);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'originalStrings'=>$originalStrings,'strings'=>$cases->strings,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
