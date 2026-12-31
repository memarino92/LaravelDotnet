<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
if(hash_file('sha256',(new \ReflectionClass(\Illuminate\Validation\Rules\AnyOf::class))->getFileName())!==hash_file('sha256',$argv[1].'/AnyOf.php'))throw new \RuntimeException('Installed AnyOf differs from pinned source.');
function resolve($abstract){return \Illuminate\Container\Container::getInstance()->make($abstract);}
function anyOfValue($value){
    if($value instanceof \Illuminate\Validation\Rules\AnyOf)return ['$anyOf'=>anyOfValue((new \ReflectionProperty($value,'rules'))->getValue($value))];
    if($value instanceof \Illuminate\Validation\Rules\In)return (string)$value;
    if($value instanceof \BackedEnum)return $value->value;
    if($value instanceof \Symfony\Component\HttpFoundation\File\UploadedFile)return ['$file'=>true,'name'=>$value->getClientOriginalName(),'length'=>$value->getSize()];
    if($value instanceof \Illuminate\Support\Stringable)return ['$stringable'=>(string)$value];
    if($value instanceof \DateTimeInterface)return ['$date'=>$value->format('Y-m-d\TH:i:s.uP')];
    if($value instanceof \stdClass)return ['$object'=>true];
    if(is_float($value))return is_finite($value)?['$float'=>$value]:['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
    if(is_string($value)&&preg_match('//u',$value)!==1)return ['$utf8Bytes'=>bin2hex($value)];
    return is_array($value)?array_map('LaravelDotnetReference\\anyOfValue',$value):$value;
}
class AnyOfCases {
    public array $rows=[];public string $method='';
    public function assertTrue($actual){$this->capture($actual,true);}
    public function assertFalse($actual){$this->capture($actual,false);}
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned AnyOf assertion mismatch in '.$this->method);}
    public function setRecordedRules($validator,$rules){$validator->originalRules=$rules;return $validator->setRules($rules);}
    public function capture($actual,$expected){
        $this->assertSame($expected,$actual);$v=RecordingValidator::$last;
        $this->rows[]=['source'=>$this->method,'input'=>anyOfValue($v->originalData),'rules'=>anyOfValue($v->originalRules),'customMessages'=>$v->originalMessages,'attributes'=>$v->originalAttributes,'valid'=>$v->messages()->isEmpty(),'messages'=>$v->messages()->all(),'errorMap'=>$v->messages()->toArray()];
    }
    public function runMethod($method){$this->method=$method;$this->setUp();$this->$method();$this->tearDown();}
    public function runNative($input,$rules,$messages=[],$attributes=[]){
        $this->setUp();$this->method='nativeAnyOfValuesAndGuards';
        $v=new RecordingValidator(resolve('translator'),$input,$rules,$messages,$attributes);
        try{$actual=$v->passes();$this->capture($actual,$actual);}
        catch(\TypeError $error){$this->rows[]=['source'=>$this->method,'input'=>anyOfValue($input),'rules'=>anyOfValue($rules),'customMessages'=>$messages,'attributes'=>$attributes,'runtimeError'=>['class'=>get_class($error),'message'=>$error->getMessage()]];}
        finally{$this->tearDown();}
    }
}
$source=file_get_contents($argv[1].'/ValidationAnyOfRuleTest.php');
$source=str_replace(['<?php','namespace Illuminate\\Tests\\Validation;','use PHPUnit\\Framework\\TestCase;','use Illuminate\\Validation\\Validator;','extends TestCase'],['','namespace LaravelDotnetReference;','','use LaravelDotnetReference\\RecordingValidator as Validator;','extends AnyOfCases'],$source);
$source=str_replace('$validator->setRules(', '$this->setRecordedRules($validator, ', $source);
eval($source);
$cases=new ValidationAnyOfRuleTest;
$methods=array_values(array_filter(get_class_methods($cases),fn($method)=>str_starts_with($method,'test')));
foreach($methods as $method)$cases->runMethod($method);
$originalCount=count($cases->rows);
$path=$argv[1].'/anyof.txt';file_put_contents($path,'abc');$file=new \Symfony\Component\HttpFoundation\File\UploadedFile($path,'note.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],['abc'],['12'],[12],[false],[true],[[]],[['x'=>1]],[[0=>'abc']],[[1=>'abc']],[[2=>'a',0=>'b']],[['photo'=>$file]],[$file],[new \stdClass],[new \Illuminate\Support\Stringable('abc')],[new \DateTimeImmutable('2024-01-01')],["\xffabc"],['taylor@laravel.com'],['3c8ff5cb-4bc1-457b-a477-1833c477b254']];
$alternatives=[[],['required|email','required|uuid:4'],['string','array'],[['file','min:1'],['string','min:3']],[['same:other']],[['photo'=>'required|file']],[[0=>'string',1=>'required']],[['required','regex:/^[a-z|]+$/']],[['exclude'],['prohibited']],[['photo'=>['required',new \Illuminate\Validation\Rules\AnyOf(['file','string'])]]]];
foreach($alternatives as $rules)foreach($states as $state)foreach(['plain','required','sometimes','nullable','bail'] as $guard){$input=['other'=>'abc'];if(count($state))$input['value']=$state[0];$rule=new \Illuminate\Validation\Rules\AnyOf($rules);$cases->runNative($input,['value'=>$guard==='plain'?[$rule]:[$guard,$rule]]);}
foreach(['value.any_of','value.Illuminate\\Validation\\Rules\\AnyOf','Illuminate\\Validation\\Rules\\AnyOf','value'] as $key)$cases->runNative(['value'=>123],['value'=>new \Illuminate\Validation\Rules\AnyOf(['string'])],[$key=>'Choose :attribute.'],['value'=>'Secret']);
$cases->runNative(['rows'=>[['value'=>'abc'],['value'=>123],[]]],['rows.*.value'=>['required',new \Illuminate\Validation\Rules\AnyOf(['string'])]],[],['rows.*.value'=>'Value :position']);
foreach(['contact\\.secret','contact.secret'] as $label)$cases->runNative(['contact.secret'=>123],['contact\\.secret'=>new \Illuminate\Validation\Rules\AnyOf(['string'])],[],[$label=>'Primary secret']);
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
