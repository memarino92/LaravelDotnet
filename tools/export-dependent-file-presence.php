<?php

namespace LaravelDotnetReference;

use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
$methods=['testValidateRequiredWith','testRequiredWithAll','testValidateRequiredWithout','testRequiredWithoutMultiple','testRequiredWithoutAll',
    'testValidatePresentWith','testValidatePresentWithAll','testValidateMissingWith','testValidateMissingWithAll','testProhibits'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php'); $body='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use Countable; use Symfony\Component\HttpFoundation\File\File; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayDependentFilePresence extends FilePresenceCases {'.$body.'}');
$names=['required_with','required_with_all','required_without','required_without_all','present_with','present_with_all','missing_with','missing_with_all','prohibits'];
$cases=new ReplayDependentFilePresence;
$cases->includeErrorKeys=true; $cases->messageRules=array_merge($cases->messageRules,$names);
foreach ($methods as $method) { $cases->method=$method; $cases->$method(); }
$originalCount=count($cases->rows);
$path=$argv[1].'/dependent-empty.txt'; file_put_contents($path,'');
$empty=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$path2=$argv[1].'/dependent-full.txt'; file_put_contents($path2,'x');
$full=new UploadedFile($path2,'full.txt',null,UPLOAD_ERR_OK,true);
$values=[[],[null],[''],[' '],[[]],[['x'=>null]],[0],[false],['text'],[$empty],[$full]];
$input=static function(array $target,array $other,array $second=[]): array {
    $result=[];
    foreach (['upload'=>$target,'other'=>$other,'second'=>$second] as $key=>$entry) if (count($entry)) $result[$key]=$entry[0];
    return $result;
};
$cases->method='dependentNativePresenceMatrix';
foreach ($values as $target) foreach ($values as $other) foreach ($names as $name) $cases->matrix($input($target,$other),$name.':other');
$cases->method='dependentTwoFieldPresenceMatrix';
foreach ([[],[null],[$empty]] as $other) foreach ([[],[null],[$full]] as $second)
    foreach ([[],[null],[''],[$empty]] as $target) foreach ($names as $name) $cases->matrix($input($target,$other,$second),$name.':other,second');
$cases->method='dependentGuardMatrix';
foreach ([[],[null],[''],[$empty]] as $target) foreach ([[],[null],[$empty]] as $other) foreach ($names as $name)
    foreach (['nullable|','bail|','sometimes|'] as $prefix) $cases->matrix($input($target,$other),$prefix.$name.':other|file');
$cases->method='dependentEmptyParameterMatrix';
foreach ($names as $name) {
    foreach ([[],[null],[$empty]] as $target) {
        if (str_starts_with($name,'present_') || str_starts_with($name,'missing_')) $cases->exceptionMatrix($input($target,[]),$name,\InvalidArgumentException::class);
        else $cases->matrix($input($target,[]),$name);
        $cases->matrix($input($target,[]),$name.':');
    }
}
$cases->method='dependentWildcardAndMessageMatrix';
foreach ($names as $name) {
    $placeholder=$name==='prohibits' ? 'other' : 'values';
    $messages=[$name=>':attribute -> :'.$placeholder.' | :'.ucfirst($placeholder).' | :'.strtoupper($placeholder).' | literal :'.($placeholder==='other'?'values':'other')];
    $attributes=['rows.*.upload'=>'Upload :position','rows.*.other'=>'Other :position','rows.*.second'=>'Second :position'];
    $data=['rows'=>[['other'=>$empty,'second'=>null],['upload'=>$empty,'other'=>$empty,'second'=>$full],['upload'=>null]]];
    $cases->scenario($data,['rows.*.upload'=>$name.':rows.*.other,rows.*.second'],$attributes,$messages);
    $cases->scenario(['profile.photo'=>$empty,'upload'=>null],['upload'=>$name.':profile\\.photo'],['profile\\.photo'=>'Photo'],[$name=>':attribute :'.$placeholder]);
    $cases->scenario(['a,b'=>$empty],['upload'=>$name.':"a,b"'],['a,b'=>'Comma field'],[$name=>':attribute :'.$placeholder]);
    $cases->scenario([''=>null],['upload'=>$name.':'],[],[$name=>':attribute :'.$placeholder]);
}
$cases->method='jsonSharedReferenceMessages';
$cases->scenario(['kind'=>'person'],['name'=>'required_with:kind,other'],['kind'=>'type'],['required_with'=>'need :attribute with :values']);
$cases->scenario([],['upload'=>'required_with_all'],[],['required_with_all'=>':attribute [values=:values] [other=:other]']);
$cases->scenario([],['upload'=>'required_without_all'],[],['required_without_all'=>':attribute [values=:Values] [other=:Other]']);
$cases->scenario(['name'=>'x','kind'=>'y','other'=>false],['name'=>'prohibits:kind,other'],['kind'=>'type'],['prohibits'=>':attribute [other=:other] [values=:values]']);
$cases->scenario(['rows'=>[['kind'=>'x'],['kind'=>'y']]],['rows.*.name'=>'required_with:rows.*.kind'],['rows.*.name'=>'Name :position','rows.*.kind'=>'Type :position'],['required_with'=>':attribute :values']);
$cases->scenario(['profile.photo'=>'x'],['name'=>'required_with:profile\\.photo'],['profile.photo'=>'Photo'],['required_with'=>':attribute :values']);
$cases->scenario(['otherFile'=>'x','HTTPFile'=>'y'],['name'=>'required_with:otherFile,HTTPFile'],[],['required_with'=>':attribute :values']);
$cases->scenario(['rows'=>[['otherFile'=>'x']]],['rows.*.name'=>'required_with:rows.*.otherFile','rows.*.otherFile'=>'present'],[],['required_with'=>':attribute :values']);
$english=require $argv[1].'/validation.php';
$cases->method='jsonDefaultReferenceMessages';
$cases->scenario(['otherFile'=>'x'],['name'=>'required_with:otherFile'],[],['required_with'=>$english['required_with']]);
$cases->rows[array_key_last($cases->rows)]['useDefaultMessages']=true;
$cases->scenario(['rows'=>[['kind'=>'x']]],['rows.*.name'=>'required_with:rows.*.kind'],['rows.*.name'=>'Name :position','rows.*.kind'=>'Type :position'],['required_with'=>$english['required_with']]);
$cases->rows[array_key_last($cases->rows)]['useDefaultMessages']=true;
$cases->scenario(['name'=>'x','kind'=>'y','other'=>false],['name'=>'prohibits:kind,other'],['kind'=>'type'],['prohibits'=>$english['prohibits']]);
$cases->rows[array_key_last($cases->rows)]['useDefaultMessages']=true;
$cases->scenario([],['upload'=>'required_with_all'],[],['required_with_all'=>$english['required_with_all']]);
$cases->rows[array_key_last($cases->rows)]['useDefaultMessages']=true;
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages,
    'adaptations'=>['Constructed empty-path Symfony files use null uploads; native Countable inputs use corresponding collections.']],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
