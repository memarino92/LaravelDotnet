<?php

namespace LaravelDotnetReference;

// Execute the existing pinned provider/attribute replay first, including its documented runtime observation.
require __DIR__.'/export-fluent-email-validation.php';
require __DIR__.'/reference-validation/replay.php';
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
if(hash_file('sha256',(new \ReflectionClass(\Egulias\EmailValidator\Validation\DNSCheckValidation::class))->getFileName())!==$manifest['fixtures']['email-dns-validation']['files']['src/Validation/DNSCheckValidation.php'])throw new \RuntimeException('Installed DNS validation differs from the pinned dependency.');
class NativeEmailDnsRecords extends \Egulias\EmailValidator\Validation\DNSGetRecordWrapper
{
    public function getRecords(string $host,int $type): \Egulias\EmailValidator\Validation\DNSRecords
    {
        return new \Egulias\EmailValidator\Validation\DNSRecords($type===DNS_AAAA?[]:[['type'=>'MX','target'=>$host==='laravel.com'?'mail.laravel.com':'.']]);
    }
}
class OfflineNativeEmailValidator extends \Egulias\EmailValidator\EmailValidator
{
    public function isValid(string $email,\Egulias\EmailValidator\Validation\EmailValidation $validation)
    {
        $strategies=$validation instanceof \Egulias\EmailValidator\Validation\MultipleValidationWithAnd?(new \ReflectionProperty($validation,'validations'))->getValue($validation):[$validation];
        foreach($strategies as $strategy)if($strategy instanceof \Egulias\EmailValidator\Validation\DNSCheckValidation)(new \ReflectionProperty($strategy,'dnsGetRecord'))->setValue($strategy,new NativeEmailDnsRecords);
        return parent::isValid($email,$validation);
    }
}
\Illuminate\Container\Container::getInstance()->bind(\Egulias\EmailValidator\EmailValidator::class,fn()=>new OfflineNativeEmailValidator);
$originalRows=$cases->rows;
$remaining='';foreach(['testValidateMxRecord','testCombiningRules'] as $method){if(!preg_match('/    public function '.$method.'\(\).*?\n    \}\n/s',$source,$match))throw new \RuntimeException('Missing email method '.$method);$remaining.=$match[0];}
eval('namespace LaravelDotnetReference; use Illuminate\Validation\Rules\Email; use Illuminate\Validation\Rule; class RemainingNativeEmailCases extends FluentEmailCases {'.$remaining.'}');
$rest=new RemainingNativeEmailCases;foreach(['testValidateMxRecord','testCombiningRules'] as $method){$rest->method=$method;$rest->$method();}
$originalRows=[...$originalRows,...$rest->rows];
function nativeEmailValue($value){
    if($value instanceof \Illuminate\Validation\Rules\Email)return ['$email'=>get_object_vars($value),'additionalRules'=>(new \ReflectionProperty($value,'customRules'))->getValue($value)];
    if($value instanceof \Symfony\Component\HttpFoundation\File\UploadedFile)return ['$file'=>true,'name'=>$value->getClientOriginalName(),'length'=>$value->getSize(),'emailFileText'=>(string)$value];
    if($value instanceof \Illuminate\Support\Stringable)return ['$stringable'=>(string)$value];
    if($value instanceof \DateTimeInterface)return ['$date'=>$value->format('Y-m-d\TH:i:s.uP')];
    if($value instanceof \stdClass)return ['$object'=>true];
    if(is_float($value))return is_finite($value)?['$float'=>$value]:['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
    return is_array($value)?array_map('LaravelDotnetReference\\nativeEmailValue',$value):$value;
}
function nativeEmailBuilder($flags,$additional=[]){
    $rule=new \Illuminate\Validation\Rules\Email;foreach($flags as $key=>$value)$rule->$key=$value;
    return $rule->rules($additional);
}
class NativeFluentEmailCases
{
    public string $method=''; public array $rows=[];
    public function run($input,$rules,$messages=[],$attributes=[]){
        $translator=new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en');
        $translator->addLines(['validation.email'=>'The :attribute must be a valid email address.'],'en');
        $container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$container->instance('translator',$translator);
        $container->bind(\Egulias\EmailValidator\EmailValidator::class,fn()=>new OfflineNativeEmailValidator);
        \Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($container);(new \Illuminate\Validation\ValidationServiceProvider($container))->register();
        $descriptors=nativeEmailValue($rules);
        $v=new RecordingValidator($translator,$input,$rules,$messages,$attributes);
        try{$v->passes();$templates=[];foreach(['email','same','string','numeric','file','required','regex','ends_with','after','exclude_if','array'] as $name)$templates[$name]=$translator->get('validation.'.$name);foreach(['min','max','between'] as $name)foreach(['string','numeric','array','file'] as $type)$templates[$name.'.'.$type]=$translator->get('validation.'.$name.'.'.$type);
            $row=['source'=>$this->method,'input'=>nativeEmailValue($input),'rules'=>$descriptors,'templates'=>$templates,'customMessages'=>$messages,'attributes'=>$attributes,'valid'=>$v->messages()->isEmpty(),'messages'=>$v->messages()->all(),'errorMap'=>$v->messages()->toArray()];}
        catch(\TypeError $error){$row=['source'=>$this->method,'input'=>nativeEmailValue($input),'rules'=>$descriptors,'runtimeError'=>['class'=>get_class($error),'message'=>$error->getMessage()]];}
        $this->rows[]=$row;return $row;
    }
}
$native=new NativeFluentEmailCases;
foreach($originalRows as $row){
    $native->method=$row['source'];$rules=[];foreach($row['rules'] as $attribute=>$declaration)$rules[$attribute]=$row['policy']===null?$declaration:nativeEmailBuilder($row['policy'],$row['additionalRules']??[]);
    $actual=$native->run($row['input'],$rules,isset($row['customMessage'])?['my_email.email'=>$row['customMessage']]:[],['my_email'=>'my email']);
    if($actual['valid']!==$row['valid'])throw new \RuntimeException('Original native fluent email observation changed '.$row['source']);
}
$originalCount=count($native->rows);
class NativeEmailUpload extends \Symfony\Component\HttpFoundation\File\UploadedFile {public function __toString():string{return 'server:/uploads/email-'.$this->getSize().'.txt';}}
$smallPath=$argv[1].'/email-small.txt';file_put_contents($smallPath,'abc');$small=new NativeEmailUpload($smallPath,'photo.txt',null,UPLOAD_ERR_OK,true);
$largePath=$argv[1].'/email-large.txt';file_put_contents($largePath,str_repeat('a',12000));$large=new NativeEmailUpload($largePath,'photo.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],['a@example.com'],['bad'],['A@EXAMPLE.COM'],['a|b@example.com'],[' space@domain.com'],[0],[1],[false],[true],[[]],[['a@example.com']],[$small],[$large],[new \stdClass],[new \Illuminate\Support\Stringable('a@example.com')],[new \DateTimeImmutable('2024-01-01')]];
$modes=[[],['rfcCompliant'=>true],['strictRfcCompliant'=>true],['nativeValidation'=>true],['nativeValidationWithUnicodeAllowed'=>true],['preventSpoofing'=>true],['validateMxRecord'=>true]];
$extras=[[],['min:8'],['same:other','max:5'],['bail','min:8'],['regex:/^[a-z|]+@example\.com$/'],['file','min:8'],['nullable'],['numeric','min:2']];
$native->method='nativeFluentEmailValues';
foreach($modes as $flags)foreach($extras as $additional)foreach($states as $state)foreach(['plain','nullable','sometimes','bail','required'] as $guard){$input=['other'=>'a@example.com'];if(count($state))$input['value']=$state[0];$rule=nativeEmailBuilder($flags,$additional);$native->run($input,['value'=>$guard==='plain'?[$rule]:[$guard,$rule]]);}
$native->method='nativeFluentEmailClassMessages';
foreach(['short','full','attribute','class-global'] as $kind)foreach(['bad',$small,new \Illuminate\Support\Stringable('bad')] as $value){
    $key=match($kind){'short'=>'value.email','full'=>'value.Illuminate\\Validation\\Rules\\Email','attribute'=>'value',default=>'Illuminate\\Validation\\Rules\\Email'};
    $native->run(['value'=>$value],['value'=>[nativeEmailBuilder([],['min:8'])]],[$key=>'Custom :attribute.']);
}
$native->method='nativeFluentEmailWildcards';
foreach(['email'=>':attribute bad email.','min'=>':attribute too small.'] as $name=>$message)$native->run(['rows'=>[['value'=>'bad'],['value'=>'a@example.com'],['value'=>null],[]]],['rows.*.value'=>[nativeEmailBuilder([],['min:8'])]],[$name=>$message],['rows.*.value'=>'Email :position']);
$native->method='nativeFluentEmailLiteralField';
foreach(['a@example.com','bad',null] as $value)$native->run(['contact.email'=>$value,'contact'=>['email'=>'different'],'other'=>'a@example.com'],['contact\\.email'=>[nativeEmailBuilder([],['same:other'])]],['email'=>':attribute invalid.','same'=>':attribute differs.'],['contact\\.email'=>'Primary email']);
foreach(['contact\\.email','contact.email'] as $label)$native->run(['contact.email'=>'bad'],['contact\\.email'=>[nativeEmailBuilder([],['min:8'])]],['Illuminate\\Validation\\Rules\\Email'=>'Class :attribute.'],[$label=>'Primary email']);
$native->run(['rows'=>[['contact.email'=>'bad']]],['rows.*.contact\\.email'=>[nativeEmailBuilder([])]],['email'=>':attribute invalid.'],['rows.*.contact\\.email'=>'Email :position']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'knownSourceRuntimeDisagreements'=>1,'dns'=>'Offline DNS supplies mail.laravel.com MX for laravel.com and a null MX for other domains.','cases'=>$native->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
