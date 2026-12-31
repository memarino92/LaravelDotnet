<?php

namespace LaravelDotnetReference;

use Illuminate\Validation\Rules\RequiredIf;
use Illuminate\Validation\Rules\RequiredUnless;
use Illuminate\Validation\Rules\ProhibitedIf;
use Illuminate\Validation\Rules\ProhibitedUnless;
use Illuminate\Validation\Rules\ExcludeIf;
use Illuminate\Validation\Rules\ExcludeUnless;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeConditionalValidator extends RecordingValidator
{
    public array $declarationRules=[],$conditionTrace=[];
    public bool $fixtureStop=false;
    public function __construct($translator,array $data,array $rules,array $messages=[],array $attributes=[]){
        $objects=new \SplObjectStorage;$restore=[];
        $describe=function($value)use(&$describe,$objects,&$restore){
            if(is_array($value))return array_map($describe,$value);
            if($value instanceof RequiredIf||$value instanceof RequiredUnless||$value instanceof ProhibitedIf||$value instanceof ProhibitedUnless||$value instanceof ExcludeIf||$value instanceof ExcludeUnless){
                if(isset($objects[$value]))return $objects[$value];
                $id='condition'.count($objects);$condition=$value->condition;$callback=$condition instanceof \Closure;
                $descriptor=['$conditional'=>(new \ReflectionClass($value))->getShortName(),'id'=>$id,'callback'=>$callback,'condition'=>$callback?null:$condition];
                $objects[$value]=$descriptor;
                if($callback){$restore[]=[$value,$condition];$value->condition=function()use($condition,$id){$result=(bool)$condition();$this->conditionTrace[]=['id'=>$id,'value'=>$result];return $result;};}
                return $descriptor;
            }
            return $value;
        };
        $this->declarationRules=$describe($rules);
        try{parent::__construct($translator,$data,$rules,$messages,$attributes);}
        finally{foreach($restore as [$rule,$condition])$rule->condition=$condition;}
    }
}
class NativeConditionalCases extends FilePresenceCases
{
    public $translator;
    public function __construct(){$this->translator=$this->getIlluminateArrayTranslator();}
    public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Pinned conditional assertion failed '.$this->method);$this->capture();}
    public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Pinned conditional assertion failed '.$this->method);$this->capture();}
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned conditional output failed '.$this->method);$this->capture();}
    public function assertArrayHasKey($key,$array){if(!array_key_exists($key,$array))throw new \RuntimeException('Missing pinned conditional output key');$this->capture();}
    public function assertArrayNotHasKey($key,$array){if(array_key_exists($key,$array))throw new \RuntimeException('Unexpected pinned conditional output key');$this->capture();}
    private function capture(){
        $v=RecordingValidator::$last;
        $row=['source'=>$this->method,'input'=>$this->convert($v->originalData),'rules'=>$v->declarationRules,'trace'=>$v->conditionTrace,'prune'=>$v->excludeUnvalidatedArrayKeys,'stop'=>$v->fixtureStop];
        if($v->messages()->isEmpty())$row['expected']=$this->convert($v->validated());else $row['errors']=$v->messages()->toArray();
        $row['templates']=[];foreach(['required','prohibited','string','file','array'] as $name)$row['templates'][$name]=$v->getTranslator()->get('validation.'.$name);
        $this->rows[]=$row;
    }
    public function run(array $input,array $rules,bool $stop=false){$v=new NativeConditionalValidator($this->getIlluminateArrayTranslator(),$input,$rules);$v->fixtureStop=$stop;$v->stopOnFirstFailure($stop);$actual=$v->passes();if($actual)$this->assertTrue($actual);else $this->assertFalse($actual);}
}
$sourceMethods=[
 'ValidationRequiredIfTest.php'=>['testRequiredIfRuleValidation'],
 'ValidationProhibitedIfTest.php'=>['testProhibitedIfRuleValidation'],
 'ValidationExcludeIfTest.php'=>['testExcludeIfRuleValidation'],
 'ValidationRequiredUnlessRuleTest.php'=>['testFieldIsRequiredWhenConditionFalse','testFieldIsOptionalWhenConditionTrue'],
 'ValidationProhibitedUnlessRuleTest.php'=>['testFieldIsProhibitedWhenConditionFalse','testFieldIsAllowedWhenConditionTrue'],
 'ValidationExcludeUnlessRuleTest.php'=>['testFieldIsExcludedWhenConditionFalse','testFieldIsKeptWhenConditionTrue'],
];
$rows=[];
foreach($sourceMethods as $file=>$methods){
 $declarations='';$source=file_get_contents($argv[1].'/'.$file);$class=pathinfo($file,PATHINFO_FILENAME);
 foreach($methods as $method){if(!preg_match('/    public function '.preg_quote($method,'/').'\(\)\s*(?::\s*\w+)?\s*\{.*?(?=\n    (?:(?:public|protected) function|#\[)|\n\})/s',$source,$match))throw new \RuntimeException('Missing pinned conditional method '.$method);$declarations.=$match[0]."\n";}
 eval('namespace LaravelDotnetReference; use LaravelDotnetReference\NativeConditionalValidator as Validator; use Illuminate\Translation\ArrayLoader; use Illuminate\Translation\Translator; use Illuminate\Validation\Rule; use Illuminate\Validation\Rules\RequiredIf; use Illuminate\Validation\Rules\ProhibitedIf; use Illuminate\Validation\Rules\ExcludeIf; class '.$class.' extends NativeConditionalCases {'.$declarations.'}');
 $name=__NAMESPACE__.'\\'.$class;$cases=new $name;
 foreach($methods as $method){$cases->method=$class.'::'.$method;$cases->$method();}
 $rows=[...$rows,...$cases->rows];
}
$originalCount=count($rows);$cases=new NativeConditionalCases;$cases->rows=$rows;
$path=$argv[1].'/conditional-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'photo.png',null,UPLOAD_ERR_OK,true);
$types=[RequiredIf::class,RequiredUnless::class,ProhibitedIf::class,ProhibitedUnless::class,ExcludeIf::class,ExcludeUnless::class];
$states=[[],[null],[''],[' '],['text'],[false],[0],[[]],[$file],[['photo'=>$file]]];
$cases->method='nativeConditionalObjectsAndGuards';
foreach($types as $type)foreach([false,true] as $enabled)foreach([false,true] as $callback)foreach($states as $state)foreach(['plain','nullable','sometimes','bail','after'] as $guard){
 $rule=new $type($callback?fn()=>$enabled:$enabled);$rules=match($guard){'plain'=>[$rule,'file'],'after'=>['file',$rule],default=>[$guard,$rule,'file']};
 $input=['keep'=>'ok'];if(count($state))$input['photo']=$state[0];$cases->run($input,['photo'=>$rules,'keep'=>'string']);
}
$cases->method='nativeConditionalWildcardPreparation';
foreach($types as $type)foreach([[],[['photo'=>$file]],[['photo'=>$file],['photo'=>null],[]]] as $items)foreach([false,true] as $stop){
 $counter=0;$rule=new $type(function()use(&$counter){return ++$counter%2===1;});
 $cases->run(['first'=>null,'rows'=>$items],['first'=>'required','rows.*.photo'=>[$rule,'file']],$stop);
}
$cases->method='nativeConditionalSharedOccurrencesAndSelection';
foreach($types as $type){$enabled=false;$rule=new $type(function()use(&$enabled){$enabled=!$enabled;return $enabled;});$cases->run(['one'=>$file,'two'=>$file,'rows'=>[['photo'=>$file],['photo'=>$file]]],['one'=>[$rule,'file'],'two'=>[$rule,'file'],'rows'=>'array','rows.*.photo'=>[$rule,'file']]);}
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
