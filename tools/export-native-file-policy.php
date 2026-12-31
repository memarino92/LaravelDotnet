<?php

namespace LaravelDotnetReference;

$nativeFileRows=[];
function nativeFileValue($value){
    if($value instanceof \Illuminate\Validation\Rules\File){
        $state=[];foreach(['allowedMimetypes','allowedExtensions','minimumFileSize','maximumFileSize','encoding','customRules'] as $name)$state[$name]=(new \ReflectionProperty($value,$name))->getValue($value);
        $state['minimumFloat']=is_float($state['minimumFileSize']);$state['maximumFloat']=is_float($state['maximumFileSize']);$state['image']=$value instanceof \Illuminate\Validation\Rules\ImageFile;
        $state['customRules']=array_map('LaravelDotnetReference\\nativeFileValue',$state['customRules']);return ['$filePolicy'=>$state];
    }
    if($value instanceof \Symfony\Component\HttpFoundation\File\File){
        return ['$file'=>true,'name'=>$value instanceof \Symfony\Component\HttpFoundation\File\UploadedFile?$value->getClientOriginalName():$value->getFilename(),'length'=>$value->getSize(),'content'=>base64_encode(file_get_contents($value->getPathname())),'mimeType'=>$value->getMimeType()];
    }
    if($value instanceof \Illuminate\Support\Stringable)return ['$stringable'=>(string)$value];
    if($value instanceof \DateTimeInterface)return ['$date'=>$value->format('Y-m-d\TH:i:s.uP')];
    if($value instanceof \stdClass)return ['$object'=>true];
    if($value instanceof \Closure)return ['$fileCallback'=>true];
    if(is_object($value)&&method_exists($value,'__toString'))return (string)$value;
    if(is_float($value))return is_finite($value)?['$float'=>$value]:['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
    if(is_string($value)&&preg_match('//u',$value)!==1)return ['$utf8Bytes'=>bin2hex($value)];
    return is_array($value)?array_map('LaravelDotnetReference\\nativeFileValue',$value):$value;
}
function observeNativeFilePolicy($source,$validator,$exception=null){
    if(!str_starts_with($source,'test')&&!str_starts_with($source,'nativeFile'))return;
    global $nativeFileRows;
    $row=['source'=>$source,'input'=>nativeFileValue($validator->originalData),'rules'=>nativeFileValue($validator->originalRules),'customMessages'=>$validator->originalMessages,'attributes'=>$validator->originalAttributes];
    if($exception)$row['runtimeError']=['class'=>get_class($exception),'message'=>$exception->getMessage()];
    else{$row['valid']=$validator->messages()->isEmpty();$row['messages']=$validator->messages()->all();$row['errorMap']=$validator->messages()->toArray();}
    $nativeFileRows[]=$row;
}
require __DIR__.'/export-file-validation.php';
$originalCount=count($nativeFileRows);$originalMethods=$methods;
function nativeFileRun($input,$rules,$messages=[],$attributes=[]){
    $validator=new RecordingValidator(resolve('translator'),$input,$rules,$messages,$attributes);
    try{$validator->passes();observeNativeFilePolicy('nativeFilePolicyComposition',$validator);}
    catch(\TypeError|\InvalidArgumentException $error){observeNativeFilePolicy('nativeFilePolicyComposition',$validator,$error);}
}
$nullEncodingDeprecations=0;
set_error_handler(static function($severity,$message)use(&$nullEncodingDeprecations){if($severity!==E_DEPRECATED||!str_starts_with($message,'mb_check_encoding(): Calling mb_check_encoding() without argument is deprecated'))return false;$nullEncodingDeprecations++;return true;});
try{
    $text=new TestUpload('good.txt',3,'abc');$png=new TestUpload('good.png',strlen(TestUploadFactory::$png),TestUploadFactory::$png);$empty=new TestUpload('empty.txt',0);
    $states=[[],[null],[''],[' '],[[]],[['x'=>1]],[0],[123],[false],[true],['abc'],[$text],[$png],[$empty],[new \stdClass],[new \Illuminate\Support\Stringable('abc')],[new \DateTimeImmutable('2024-01-01')],["\xffabc"]];
    $policies=[new \Illuminate\Validation\Rules\File,\Illuminate\Validation\Rules\File::types('text/plain')->extensions('txt')->min(1),\Illuminate\Validation\Rules\File::image(),\Illuminate\Validation\Rules\File::image(true)->max(1),(new \Illuminate\Validation\Rules\File)->rules(['bail','min:1']),(new \Illuminate\Validation\Rules\File)->rules(['nullable','min:1']),(new \Illuminate\Validation\Rules\File)->rules(['required']),(new \Illuminate\Validation\Rules\File)->rules(['regex:/^[a-z|]+$/']),(new \Illuminate\Validation\Rules\File)->encoding('UTF-8'),(new \Illuminate\Validation\Rules\File)->rules(function($attribute,$value,$fail){if(!$value instanceof \Symfony\Component\HttpFoundation\File\UploadedFile||!str_starts_with($value->getClientOriginalName(),'good'))$fail('File callback failed.');})];
    foreach($policies as $policy)foreach($states as $state)foreach(['plain','required','sometimes','nullable','bail'] as $guard){$input=[];if(count($state))$input['value']=$state[0];nativeFileRun($input,['value'=>$guard==='plain'?[$policy]:[$guard,$policy]]);}
    foreach([false,true] as $image)foreach(['short','full','attribute','global'] as $kind){$rule=$image?\Illuminate\Validation\Rules\File::image()->min(10):(new \Illuminate\Validation\Rules\File)->extensions('png')->min(10);$class=get_class($rule);$alias=$image?'image_file':'file';$key=match($kind){'short'=>'value.'.$alias,'full'=>'value.'.$class,'attribute'=>'value',default=>$class};nativeFileRun(['value'=>$text],['value'=>[$rule]],[$key=>'Invalid :attribute.']);}
    foreach(['contact\\.file','contact.file'] as $label)nativeFileRun(['contact.file'=>$text],['contact\\.file'=>[(new \Illuminate\Validation\Rules\File)->extensions('png')]],[],[$label=>'Primary upload']);
    foreach(['contact\\.file','contact.file'] as $label)nativeFileRun(['contact.file'=>'abc'],['contact\\.file'=>[new \Illuminate\Validation\Rules\File]],[],[$label=>'Primary upload']);
    nativeFileRun(['rows'=>[['file'=>$text],['file'=>$png],[]]],['rows.*.file'=>['required',(new \Illuminate\Validation\Rules\File)->extensions('png')]],[],['rows.*.file'=>'Upload :position']);
    if($nullEncodingDeprecations!==3)throw new \RuntimeException('Unexpected native file null-content encoding deprecation count.');
    file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'originalMethods'=>$originalMethods,'cases'=>$nativeFileRows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
}finally{restore_error_handler();foreach(TestUpload::$paths as $path)if(is_file($path))unlink($path);}
