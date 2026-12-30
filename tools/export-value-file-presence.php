<?php

namespace LaravelDotnetReference;

use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
$methods=['testRequiredIf','testRequiredIfArrayToStringConversationErrorException','testRequiredUnless','testProhibitedIf','testProhibitedUnless',
    'testValidatePresentIf','testValidatePresentUnless','testValidateMissingIf','testValidateMissingUnless'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php'); $body='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use Countable; use Symfony\Component\HttpFoundation\File\File; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayValueFilePresence extends FilePresenceCases {'.$body.'}');
$names=['required_if','required_unless','present_if','present_unless','missing_if','missing_unless','prohibited_if','prohibited_unless'];
$cases=new ReplayValueFilePresence;
$cases->includeErrorKeys=true; $cases->messageRules=array_merge($cases->messageRules,$names,['boolean','array']);
foreach ($methods as $method) { $cases->method=$method; $cases->$method(); }
$originalCount=count($cases->rows);
$path=$argv[1].'/value-empty.txt'; file_put_contents($path,'');
$file=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$targets=[[],[null],[''],[[]],[0],[$file]];
$flags=[[],[null],[false],[true],[0],[1],[0.0],[1.0],['0'],['1'],['true'],['false'],['enabled'],[[]],[['x']],[$file]];
$input=static function(array $target,array $flag): array {
    $result=[]; if(count($target))$result['upload']=$target[0];if(count($flag))$result['flag']=$flag[0];return $result;
};
$cases->method='nativeValueConditionMatrix';
foreach ($targets as $target) foreach ($flags as $flag) foreach ($names as $name)
    foreach (['enabled','true','false','null','0','1'] as $parameter) $cases->matrix($input($target,$flag),$name.':flag,'.$parameter);
$cases->method='booleanHintValueConditionMatrix';
foreach ($flags as $flag) foreach ($names as $name) foreach (['true','false','null'] as $parameter)
    foreach (['boolean','boolean:strict','bool','Boolean'] as $boolean) $cases->scenario($input([],$flag),['flag'=>'nullable|'.$boolean,'upload'=>$name.':flag,'.$parameter],[],[]);
$cases->method='valueConditionGuardMatrix';
foreach ([[],[null],[$file]] as $target) foreach ([[],[null],['enabled']] as $flag) foreach ($names as $name)
    foreach (['nullable|','sometimes|','bail|'] as $prefix) $cases->matrix($input($target,$flag),$prefix.$name.':flag,enabled|file');
$cases->method='valueConditionParameterMatrix';
foreach ($names as $name) foreach (['',':flag'] as $suffix) {
    $cases->exceptionMatrix(str_starts_with($name,'prohibited_')?['upload'=>$file]:[],$name.$suffix,\InvalidArgumentException::class);
    if (str_starts_with($name,'prohibited_')) $cases->matrix([],$name.$suffix);
}
foreach ($names as $name) foreach (['', 'null'] as $parameter) {
    $cases->matrix(['flag'=>null],$name.':flag,'.$parameter);
    $cases->matrix([],$name.':flag,'.$parameter);
}
$cases->method='nativeBooleanAndArrayTypes';
foreach ([true,false,0,1,0.0,1.0,2,'0','1','true','',null,[],['x'],['x'=>1],$file] as $value)
    foreach (['boolean','boolean:strict','nullable|boolean','array','array:x','nullable|array'] as $rule) $cases->matrix(['upload'=>$value],$rule);
$cases->method='valueConditionWildcardMessages';
foreach ($names as $name) {
    $message=':attribute / :other :Other :OTHER / :value :Value :VALUE / :values :Values :VALUES';
    $data=['rows'=>[['flag'=>'enabled'],['upload'=>$file,'flag'=>'enabled'],['flag'=>'disabled'],['upload'=>null,'flag'=>false]]];
    $cases->scenario($data,['rows.*.upload'=>$name.':rows.*.flag,enabled,true'],['rows.*.upload'=>'Upload :position','rows.*.flag'=>'Flag :position'],[$name=>$message]);
    $cases->scenario(['profile.flag'=>'enabled'],['upload'=>$name.':profile\\.flag,enabled'],['profile.flag'=>'Mode'],[$name=>$message],['profile.flag'=>['enabled'=>'active mode']]);
    $cases->scenario(['rows'=>[['flag'=>'part.0'],['upload'=>$file,'flag'=>'part.1']]],['rows.*.upload'=>$name.':rows.*.flag,part.*'],[],[$name=>$message]);
    $cases->scenario(['flag'=>'a,b'],['upload'=>$name.':flag,"a,b"'],[],[$name=>$message]);
}
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages,'originalCountAssertions'=>$cases->counts,
    'adaptations'=>['Constructed empty-path Symfony files use null uploads; native Countable inputs use corresponding collections.','Float values retain explicit markers so native boolean checks can distinguish them from integers.']],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
