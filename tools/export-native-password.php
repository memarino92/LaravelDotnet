<?php

namespace LaravelDotnetReference;

require __DIR__.'/export-password-validation.php';
$legacyRows=$cases->rows;
function nativePasswordValue($value){
    if($value instanceof \Illuminate\Validation\Rules\Password){$state=$value->appliedRules();$state['customRules']=array_map('LaravelDotnetReference\\nativePasswordValue',$state['customRules']);foreach(['required','sometimes'] as $name)$state[$name]=(new \ReflectionProperty($value,$name))->getValue($value);return ['$password'=>$state];}
    if($value instanceof \Closure)return ['$passwordCallback'=>'closure'];
    if($value instanceof \Illuminate\Contracts\Validation\Rule)return ['$passwordCallback'=>'object'];
    if($value instanceof \Symfony\Component\HttpFoundation\File\UploadedFile)return ['$file'=>true,'name'=>$value->getClientOriginalName(),'length'=>$value->getSize()];
    if($value instanceof \Illuminate\Support\Stringable)return ['$stringable'=>(string)$value];
    if($value instanceof \DateTimeInterface)return ['$date'=>$value->format('Y-m-d\TH:i:s.uP')];
    if($value instanceof \stdClass)return ['$object'=>true];
    if(is_float($value))return is_finite($value)?['$float'=>$value]:['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
    if(is_string($value)&&preg_match('//u',$value)!==1)return ['$utf8Bytes'=>bin2hex($value)];
    return is_array($value)?array_map('LaravelDotnetReference\\nativePasswordValue',$value):$value;
}
$remainingMethods=['testItCanUseDefault','testItCanSetDefaultUsing','testItCannotSetDefaultUsingGivenString','testCanRetrieveAllRulesApplied','testItCanReturnsAsUnpackedArray','testToPasswordRulesString'];$body='';
foreach($remainingMethods as $method){if(!preg_match('/    public function '.$method.'\(\).*?\n    \}\n/s',$source,$match))throw new \RuntimeException('Missing password method '.$method);$body.=$match[0];}
$body=str_replace('$password->appliedRules()','$this->observeApplied($password)',$body);
$body=str_replace(['[...Password::required()]','[...Password::sometimes()]'],['$this->observeTokens(Password::required())','$this->observeTokens(Password::sometimes())'],$body);
$body=preg_replace('/(Password::min\([^()]*\)(?:->\w+\([^()]*\))*)->toPasswordRulesString\(\)/','$this->observeHint($1)',$body);
eval('namespace LaravelDotnetReference; use Illuminate\Validation\Rules\Password; use InvalidArgumentException; class RemainingNativePasswordCases extends PasswordCases {public array $inspections=[];public ?\Throwable $expectedException=null;public function expectExceptionObject($exception){$this->expectedException=$exception;}public function observeApplied($rule){$actual=$rule->appliedRules();$this->inspections[]=["kind"=>"applied","rule"=>nativePasswordValue($rule),"expected"=>$actual];return $actual;}public function observeTokens($rule){$actual=[...$rule];$this->inspections[]=["kind"=>"tokens","rule"=>nativePasswordValue($rule),"expected"=>$actual];return $actual;}public function observeHint($rule){$actual=$rule->toPasswordRulesString();$this->inspections[]=["kind"=>"hint","rule"=>nativePasswordValue($rule),"expected"=>$actual];return $actual;}'.$body.'}');
$rest=new RemainingNativePasswordCases;
foreach($remainingMethods as $method){$rest->reset();$rest->method=$method;$rest->expectedException=null;try{$rest->$method();}catch(\InvalidArgumentException $error){if(!$rest->expectedException||!str_contains($error->getMessage(),$rest->expectedException->getMessage()))throw $error;$rest->expectedException=null;}if($rest->expectedException)throw new \RuntimeException('Expected password defaults exception was not raised.');}
$legacyRows=[...$legacyRows,...$rest->rows];$rest->reset();
function nativePasswordCallback($kind){
    if($kind==='closure')return function($attribute,$value,$fail){if($value!=='aa')$fail('Custom rule closure failed');};
    return new class implements \Illuminate\Contracts\Validation\Rule {public function passes($attribute,$value){return $value==='aa';}public function message(){return 'Custom rule object failed';}};
}
function nativePasswordBuilder($state){
    $rule=new \Illuminate\Validation\Rules\Password($state['min']??3);
    foreach(['max','mixedCase','letters','numbers','symbols'] as $name)if(isset($state[$name])&&($name==='max'||$state[$name]))$rule->$name(...($name==='max'?[$state[$name]]:[]));
    if($state['uncompromised']??false)$rule->uncompromised($state['compromisedThreshold']??0);
    foreach(['required','sometimes'] as $name)if($state[$name]??false)(new \ReflectionProperty($rule,$name))->setValue($rule,true);
    $rules=[];foreach($state['customRules']??[] as $extra)$rules[]=is_array($extra)&&isset($extra['callback'])?nativePasswordCallback($extra['callback']):$extra;
    return $rule->rules($rules);
}
class NativePasswordCases
{
    public string $method='';public array $rows=[],$trace=[];
    public function run($input,$rules,$counts=[],$messages=[],$attributes=[]){
        $this->trace=[];$translator=new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en');
        $container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$container->instance('translator',$translator);
        \Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($container);(new \Illuminate\Validation\ValidationServiceProvider($container))->register();
        $owner=$this;$container->instance(\Illuminate\Contracts\Validation\UncompromisedVerifier::class,new class($counts,$owner) implements \Illuminate\Contracts\Validation\UncompromisedVerifier {
            public function __construct(private array $counts,private NativePasswordCases $owner){}
            public function verify($data){$this->owner->trace[]=['value'=>nativePasswordValue($data['value']),'threshold'=>$data['threshold']];return ($this->counts[$data['value']]??0)<=$data['threshold'];}
        });
        $descriptors=nativePasswordValue($rules);$v=new RecordingValidator($translator,$input,$rules,$messages,$attributes);
        try{$v->passes();$templates=[];foreach(['string','required','confirmed','same','regex','file','numeric','password.mixed','password.letters','password.symbols','password.numbers','password.uncompromised'] as $name)$templates[$name]=$translator->get('validation.'.$name);foreach(['min','max'] as $name)foreach(['string','numeric','array','file'] as $type)$templates[$name.'.'.$type]=$translator->get('validation.'.$name.'.'.$type);
            $row=['source'=>$this->method,'input'=>nativePasswordValue($input),'rules'=>$descriptors,'counts'=>$counts,'trace'=>$this->trace,'templates'=>$templates,'customMessages'=>$messages,'attributes'=>$attributes,'valid'=>$v->messages()->isEmpty(),'messages'=>$v->messages()->all(),'errorMap'=>$v->messages()->toArray()];}
        catch(\TypeError $error){$row=['source'=>$this->method,'input'=>nativePasswordValue($input),'rules'=>$descriptors,'counts'=>$counts,'trace'=>$this->trace,'runtimeError'=>['class'=>get_class($error),'message'=>$error->getMessage()]];}
        $this->rows[]=$row;return $row;
    }
}
$native=new NativePasswordCases;
foreach($legacyRows as $row){$native->method=$row['source'];$policy=nativePasswordBuilder($row['policy']);$rules=array_map(fn($token)=>$token==='policy'?$policy:$token,explode('|',$row['declaration']));$value=$row['input'][$row['attribute']]??null;$counts=is_string($value)?[$value=>$row['breachCount']]:[];
    $actual=$native->run($row['input'],[$row['attribute']=>$rules],$counts,$row['customMessages']);if($actual['valid']!==$row['valid'])throw new \RuntimeException('Original native password observation changed '.$row['source']);
}
$originalCount=count($native->rows);$native->method='nativePasswordValuesAndGuards';
$path=$argv[1].'/password-small.txt';file_put_contents($path,'abc');$small=new \Symfony\Component\HttpFoundation\File\UploadedFile($path,'secret.txt',null,UPLOAD_ERR_OK,true);
$path=$argv[1].'/password-large.txt';file_put_contents($path,str_repeat('x',12000));$large=new \Symfony\Component\HttpFoundation\File\UploadedFile($path,'secret.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],["\n"],[[]],[0],[123],[false],[true],['aa'],['ab'],['aaaa'],['Ab1!'],["A\nb1!"],['µЖ1!'],["\xffA1!"],[$small],[$large],[new \stdClass],[new \Illuminate\Support\Stringable('Ab1!')],[new \DateTimeImmutable('2024-01-01')]];
$policies=[[],['mixedCase'=>true,'letters'=>true,'numbers'=>true,'symbols'=>true],['max'=>4],['uncompromised'=>true],['uncompromised'=>true,'compromisedThreshold'=>2],['required'=>true],['sometimes'=>true],['customRules'=>['bail','max:4']],['customRules'=>['regex:/^[a-z|]+$/']],['customRules'=>['file','min:8']],['customRules'=>['nullable']],['customRules'=>['numeric','min:2']],['customRules'=>[['callback'=>'closure']]],['customRules'=>[['callback'=>'object']]]];
foreach($policies as $state)foreach($states as $value)foreach(['plain','nullable','sometimes','bail','required'] as $guard){$input=[];if(count($value))$input['value']=$value[0];$rule=nativePasswordBuilder($state);$native->run($input,['value'=>$guard==='plain'?[$rule]:[$guard,$rule]],['Ab1!'=>2,''=>1]);}
$native->method='nativePasswordClassMessages';foreach(['short','full','attribute','class-global'] as $kind)foreach(['ab',$small] as $value){$key=match($kind){'short'=>'value.password','full'=>'value.Illuminate\\Validation\\Rules\\Password','attribute'=>'value',default=>'Illuminate\\Validation\\Rules\\Password'};$native->run(['value'=>$value],['value'=>[nativePasswordBuilder(['min'=>8,'letters'=>true,'numbers'=>true])]],[],[$key=>'Custom :attribute.']);}
$native->method='nativePasswordWildcardAndLiteralLabels';$native->run(['rows'=>[['value'=>'ab'],['value'=>null],[]]],['rows.*.value'=>[nativePasswordBuilder(['numbers'=>true])]],[],[],['rows.*.value'=>'Secret :position']);
foreach(['contact\\.secret','contact.secret'] as $label)$native->run(['contact.secret'=>'ab'],['contact\\.secret'=>[nativePasswordBuilder([])]],[],[],[$label=>'Primary secret']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'originalMethods'=>24,'inspections'=>$rest->inspections,'cases'=>$native->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
