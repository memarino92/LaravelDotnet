<?php

namespace LaravelDotnetReference;

use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
$methods=['testValidateAccepted','testValidateDeclined','testValidateAcceptedIf','testValidateDeclinedIf'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php'); $body='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeAcceptance extends FilePresenceCases {'.$body.'}');
$names=['accepted','declined','accepted_if','declined_if'];
$cases=new ReplayNativeAcceptance; $cases->includeErrorKeys=true;
$cases->messageRules=array_merge($cases->messageRules,$names,['boolean']);
foreach ($methods as $method) { $cases->method=$method; $cases->$method(); }
$originalCount=count($cases->rows);
$path=$argv[1].'/acceptance-empty.txt'; file_put_contents($path,'');
$file=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],[[]],[[1]],[false],[true],[0],[1],[0.0],[1.0],['0'],['1'],['true'],['false'],['yes'],['no'],['on'],['off'],['YES'],['enabled'],[$file]];
$input=static function(array $target,array $flag=[]): array {
    $data=[];if(count($target))$data['upload']=$target[0];if(count($flag))$data['flag']=$flag[0];return $data;
};
$cases->method='nativeAcceptanceTypes';
foreach ($states as $state) foreach (['accepted','declined'] as $name) foreach (['','nullable|','sometimes|','bail|'] as $prefix)
    $cases->matrix($input($state),$prefix.$name);
$cases->method='nativeConditionalAcceptance';
foreach ($states as $target) foreach ([[],[null],[false],[true],[0],[1],['enabled'],['true'],[[]],[$file]] as $flag)
    foreach (['accepted_if','declined_if'] as $name) foreach (['enabled','true','false','null','0','1'] as $parameter)
        $cases->matrix($input($target,$flag),$name.':flag,'.$parameter);
$cases->method='acceptanceBooleanHints';
foreach ([false,true,0,1,'0','1',[],['x'],$file] as $flag) foreach (['accepted_if','declined_if'] as $name)
    foreach (['true','false'] as $parameter) foreach (['boolean','boolean:strict','bool'] as $boolean)
        $cases->scenario(['flag'=>$flag],['flag'=>'nullable|'.$boolean,'upload'=>$name.':flag,'.$parameter],[],[]);
$cases->method='acceptanceGuards';
foreach ([[],[null],[$file]] as $target) foreach (['enabled','disabled'] as $flag) foreach (['accepted_if','declined_if'] as $name)
    foreach (['nullable|','sometimes|','bail|'] as $prefix) $cases->matrix($input($target,[$flag]),$prefix.$name.':flag,enabled|file');
$cases->method='acceptanceParameters';
foreach (['accepted_if','declined_if'] as $name) foreach (['',':flag'] as $suffix)
    $cases->exceptionMatrix([],$name.$suffix,\InvalidArgumentException::class);
$cases->method='acceptanceMessages';
foreach (['accepted_if','declined_if'] as $name) {
    $template=':attribute / :other :Other :OTHER / :value :Value :VALUE / :values :Values :VALUES';
    $cases->scenario(['rows'=>[['flag'=>'enabled'],['flag'=>'disabled','upload'=>$file],['flag'=>'enabled','upload'=>$file]]],
        ['rows.*.upload'=>$name.':rows.*.flag,enabled'],['rows.*.upload'=>'Consent :position','rows.*.flag'=>'Flag'],[$name=>$template]);
    $cases->scenario(['profile.flag'=>'enabled'],['upload'=>$name.':profile\\.flag,enabled'],['profile.flag'=>'Mode'],[$name=>$template],['profile.flag'=>[''=>'empty']]);
    $cases->scenario(['flag'=>'a,b'],['upload'=>$name.':flag,"a,b"'],[],[$name=>$template],['flag'=>['a,b'=>'choice']]);
    $cases->scenario(['rows'=>[['flag'=>'part.0'],['flag'=>'part.1','upload'=>'yes']]],['rows.*.upload'=>$name.':rows.*.flag,part.*'],[],[$name=>$template]);
}
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages],
    JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
