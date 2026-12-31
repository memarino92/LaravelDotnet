<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
foreach(['NestedRules','Rule','ValidationRuleParser','ValidationData','ConditionalRules'] as $class)if(hash_file('sha256',(new \ReflectionClass('Illuminate\\Validation\\'.$class))->getFileName())!==hash_file('sha256',$argv[1].'/'.$class.'.php'))throw new \RuntimeException('Installed '.$class.' differs from pinned source.');
$forEachSequence=0;$forEachTrace=[];
function forEachValue($value){
    if($value instanceof TrackedNestedRules)return ['$forEach'=>$value->id];
    if($value instanceof \Symfony\Component\HttpFoundation\File\UploadedFile)return ['$file'=>true,'name'=>$value->getClientOriginalName(),'length'=>$value->getSize()];
    if($value instanceof \Illuminate\Validation\ConditionalRules){$state=[];foreach(['condition','rules','defaultRules'] as $name)$state[$name]=forEachValue((new \ReflectionProperty($value,$name))->getValue($value));return ['$conditional'=>$state];}
    if(is_string($value)){
        $hash=(new \ReflectionProperty(\Illuminate\Validation\Validator::class,'placeholderHash'))->getValue();
        return $hash?str_replace(['__dot__'.$hash,'__asterisk__'.$hash],['__dot__{placeholder}','__asterisk__{placeholder}'],$value):$value;
    }
    if(is_array($value)){$result=[];foreach($value as $key=>$item)$result[is_string($key)?forEachValue($key):$key]=forEachValue($item);return $result;}
    return $value;
}
class TrackedNestedRules extends \Illuminate\Validation\NestedRules {
    public readonly int $id;
    public function __construct($callback){global $forEachSequence;$this->id=++$forEachSequence;$id=$this->id;parent::__construct(function($value,$attribute,$data,$context)use($callback,$id){global $forEachTrace;$result=$callback($value,$attribute,$data,$context);$forEachTrace[]=['id'=>$id,'value'=>forEachValue($value),'attribute'=>forEachValue($attribute),'data'=>forEachValue($data),'context'=>forEachValue($context),'result'=>forEachValue($result)];return $result;});}
}
class ForEachRuleFactory extends \Illuminate\Validation\Rule {public static function forEach($callback){return new TrackedNestedRules($callback);}}
class ForEachCases {
    public string $method=''; public array $rows=[];
    public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Expected original forEach failure in '.$this->method);}
    public function assertEquals($expected,$actual){
        if($expected!=$actual)throw new \RuntimeException('Original forEach messages differ in '.$this->method);
        $this->record(RecordingValidator::$last);
    }
    public function record($v){
        global $forEachTrace;
        $this->rows[]=['source'=>$this->method,'input'=>forEachValue($v->originalData),'rules'=>forEachValue($v->originalRules),'trace'=>$forEachTrace,'compiledRules'=>forEachValue($v->getRules()),'implicitAttributes'=>forEachValue((new \ReflectionProperty($v,'implicitAttributes'))->getValue($v)),'customMessages'=>$v->originalMessages,'attributes'=>$v->originalAttributes,'valid'=>$v->messages()->isEmpty(),'messages'=>$v->messages()->all(),'errorMap'=>$v->messages()->toArray()];
    }
}
$source=file_get_contents($argv[1].'/ValidationForEachTest.php');
$source=str_replace(['<?php','namespace Illuminate\\Tests\\Validation;','use PHPUnit\\Framework\\TestCase;','use Illuminate\\Validation\\Rule;','use Illuminate\\Validation\\Validator;','extends TestCase'],['','namespace LaravelDotnetReference;','','use LaravelDotnetReference\\ForEachRuleFactory as Rule;','use LaravelDotnetReference\\RecordingValidator as Validator;','extends ForEachCases'],$source);
eval($source);$cases=new ValidationForEachTest;
$methods=array_values(array_filter(get_class_methods($cases),fn($method)=>str_starts_with($method,'test')));
foreach($methods as $method){$forEachSequence=0;$forEachTrace=[];$cases->method=$method;$cases->$method();}
$originalCount=count($cases->rows);
$states=[[],['items'=>null],['items'=>[]],['items'=>[null]],['items'=>['abc']],['items'=>[['value'=>'abc']]],['items'=>[['value'=>true],[]]],['items'=>[''=>['value'=>false],'x'=>['value'=>1]]],['items'=>[2=>['value'=>'abc']]],['items'=>true],['items'=>['value'=>'abc']]];
$factories=[fn()=>['required','string'],fn()=>'required|string',fn()=>['value'=>'required|string'],fn()=>['value'=>ForEachRuleFactory::forEach(fn()=>['required','integer'])],fn()=>ForEachRuleFactory::when(true,['accepted'],['declined']),fn()=>ForEachRuleFactory::when(false,['accepted'],['declined']),fn()=>[]];
foreach($states as $state)foreach(['items.*','items.*.value','items','items.value'] as $attribute)foreach($factories as $factory)foreach([false,true] as $wrapped){
    $forEachSequence=0;$forEachTrace=[];$diagnostics=[];$cases->method='forEachCompilationShapesAndGuards';
    $input=['other'=>'constant',...$state];$rule=ForEachRuleFactory::forEach($factory);$rules=[$attribute=>$wrapped?[$rule]:$rule];
    set_error_handler(static function($severity,$message)use(&$diagnostics){
        $known=$severity===E_WARNING&&str_starts_with($message,'Undefined array key ')
            ||$severity===E_DEPRECATED&&in_array($message,['str_contains(): Passing null to parameter #1 ($haystack) of type string is deprecated','trim(): Passing null to parameter #1 ($string) of type string is deprecated'],true);
        if(!$known)throw new \RuntimeException('Unexpected reference diagnostic: '.$message);
        $diagnostics[]=['severity'=>$severity,'message'=>$message];return true;
    });
    try{$v=new RecordingValidator($cases->getIlluminateArrayTranslator(),$input,$rules);$v->passes();$cases->record($v);}
    finally{restore_error_handler();}
    $cases->rows[array_key_last($cases->rows)]['diagnostics']=$diagnostics;
}
foreach([
    [['other'=>'constant',0=>['abc']],'0.*'],
    [['other'=>'constant',0=>'abc'],'*'],
    [['other'=>'constant',0=>['value'=>'abc']],'*'],
] as [$input,$attribute]){
    $forEachSequence=0;$forEachTrace=[];$cases->method='forEachRootWildcardAndNumericPrefix';
    $v=new RecordingValidator($cases->getIlluminateArrayTranslator(),$input,[$attribute=>ForEachRuleFactory::forEach(fn()=>['required','string'])]);$v->passes();$cases->record($v);
}
foreach([
    [['items'=>['a.b'=>['value'=>'abc'],'*'=>['value'=>null]]],'items.*.value',[]],
    [['contact.secret'=>null],'contact\\.secret',['contact.secret'=>'Secret']],
    [['contact.secret'=>null],'contact\\.secret',['contact\\.secret'=>'Secret']],
] as [$input,$attribute,$labels]){
    $forEachSequence=0;$forEachTrace=[];$cases->method='forEachLiteralNamesAndLabels';
    $v=new RecordingValidator($cases->getIlluminateArrayTranslator(),$input,[$attribute=>ForEachRuleFactory::forEach(fn()=>['required','string'])],['required'=>'Need :attribute.'],$labels);$v->passes();$cases->record($v);
}
$diagnosticCount=array_sum(array_map(fn($row)=>count($row['diagnostics']??[]),$cases->rows));
foreach([
    [['items'=>['a.b'=>['value'=>'abc'],'*'=>['value'=>null]]],'items.*.value'],
    [['contact.secret'=>'abc'],'contact\\.secret'],
] as [$input,$attribute]){
    $forEachSequence=0;$forEachTrace=[];$cases->method='forEachLiteralDependentReferences';
    $v=new RecordingValidator($cases->getIlluminateArrayTranslator(),$input,[$attribute=>ForEachRuleFactory::forEach(fn($value,$key)=>['same:'.$key])]);$v->passes();$cases->record($v);
}
$path=$argv[1].'/foreach-opaque.txt';file_put_contents($path,'abc');$upload=new \Symfony\Component\HttpFoundation\File\UploadedFile($path,'doc.txt',null,UPLOAD_ERR_OK,true);
$forEachSequence=0;$forEachTrace=[];$opaqueDiagnostics=[];$cases->method='forEachOpaqueUploadChildren';
set_error_handler(static function($severity,$message)use(&$opaqueDiagnostics){if($severity!==E_DEPRECATED||!str_contains($message,'Creation of dynamic property Symfony\\Component\\HttpFoundation\\File\\UploadedFile::$value'))throw new \RuntimeException('Unexpected opaque-upload diagnostic: '.$message);$opaqueDiagnostics[]=['severity'=>$severity,'message'=>$message];return true;});
try{$v=new RecordingValidator($cases->getIlluminateArrayTranslator(),['items'=>[$upload,['value'=>'abc']]],['items.*.value'=>ForEachRuleFactory::forEach(fn()=>['required','string'])]);$v->passes();$cases->record($v);}
finally{restore_error_handler();}
$cases->rows[array_key_last($cases->rows)]['diagnostics']=$opaqueDiagnostics;
if(count($opaqueDiagnostics)!==1)throw new \RuntimeException('Unexpected opaque-upload diagnostic count.');
if($diagnosticCount!==604)throw new \RuntimeException('Unexpected forEach reference diagnostic count.');
$diagnosticCount+=count($opaqueDiagnostics);
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'originalCount'=>$originalCount,'diagnosticCount'=>$diagnosticCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
