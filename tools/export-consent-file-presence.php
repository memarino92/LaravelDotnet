<?php

namespace LaravelDotnetReference;

use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
$methods=['testValidateRequiredAcceptedIf','testValidateRequiredIfDeclined','testValidateProhibitedAcceptedIf','testValidateProhibitedDeclinedIf'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php'); $body='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayConsentFilePresence extends FilePresenceCases {'.$body.'}');
$names=['required_if_accepted','required_if_declined','prohibited_if_accepted','prohibited_if_declined'];
$cases=new ReplayConsentFilePresence; $cases->includeErrorKeys=true;
$cases->messageRules=array_merge($cases->messageRules,$names);
foreach ($methods as $method) { $cases->method=$method; $cases->$method(); }
$originalCount=count($cases->rows);
$path=$argv[1].'/consent-empty.txt'; file_put_contents($path,'');
$file=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$targets=[[],[null],[''],[[]],[0],[false],[$file]];
$flags=[[],[null],[false],[true],[0],[1],[0.0],[1.0],['0'],['1'],['true'],['false'],['yes'],['no'],['on'],['off'],['YES'],['enabled'],[[]],[['x']],[$file]];
$cases->method='nativeConsentMatrix';
foreach ($targets as $target) foreach ($flags as $flag) foreach ($names as $name) {
    $data=[];if(count($target))$data['upload']=$target[0];if(count($flag))$data['flag']=$flag[0];
    $cases->matrix($data,$name.':flag');
}
$cases->method='consentGuardMatrix';
foreach ([[],[null],[$file]] as $target) foreach (['yes','no',null] as $flag) foreach ($names as $name)
    foreach (['nullable|','sometimes|','bail|'] as $prefix) {
        $data=['flag'=>$flag];if(count($target))$data['upload']=$target[0];
        $cases->matrix($data,$prefix.$name.':flag|file');
    }
$cases->method='consentParameters';
foreach ($names as $name) {
    $cases->exceptionMatrix(['upload'=>$file],$name,\InvalidArgumentException::class);
    if(str_starts_with($name,'prohibited_'))$cases->matrix([],$name);
    $cases->matrix(['flag'=>'yes'],$name.':flag,ignored');
}
$cases->method='consentWildcardMessages';
foreach ($names as $name) {
    $cases->scenario(['rows'=>[['flag'=>'yes'],['flag'=>'no','upload'=>$file],['flag'=>'yes','upload'=>$file],['flag'=>'no']]],
        ['rows.*.upload'=>$name.':rows.*.flag'],['rows.*.upload'=>'Upload :position','rows.*.flag'=>'Flag :position'],
        [$name=>':attribute / :other :Other :OTHER / :value :values']);
    $cases->scenario(['profile.flag'=>'yes','upload'=>$file],['upload'=>$name.':profile\\.flag'],['profile.flag'=>'Mode'],
        [$name=>':attribute / :other :Other :OTHER']);
}
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages],
    JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
