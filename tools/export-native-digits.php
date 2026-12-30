<?php

namespace LaravelDotnetReference;

use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');
$method='testValidateDigits';
if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeDigits extends FilePresenceCases {'.$match[0].'}');
$names=['digits','digits_between','min_digits','max_digits'];
$cases=new ReplayNativeDigits; $cases->includeErrorKeys=true;
$cases->messageRules=array_merge($cases->messageRules,$names,['numeric','integer','max.string','max.numeric']);
$cases->method=$method;$cases->$method();$originalCount=count($cases->rows);
$path=$argv[1].'/digits-empty.txt';file_put_contents($path,'');
$file=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],[[]],[['12']],[false],[true],[0],[12],[-12],[12.0],[12.5],[1e14],['0'],['00'],['012'],['12'],['+12'],['-12'],['12.0'],['1e2'],['١٢'],['１２'],['12 '],["12\n"],['ab'],[$file]];
$cases->method='nativeDigitTypes';
foreach ($states as $state) foreach (['digits:2','digits:0','digits_between:1,3','digits_between:3,1','min_digits:2','min_digits:0','max_digits:2','max_digits:0'] as $rule) {
    $data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$rule);
}
$cases->method='digitGuards';
foreach ([[],[null],[''],[$file]] as $state) foreach (['digits:2','digits_between:1,3','min_digits:2','max_digits:2'] as $rule)
    foreach (['nullable|','sometimes|','bail|'] as $prefix) {
        $data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$prefix.$rule.'|file');
    }
$cases->method='digitParameters';
foreach ($names as $name) {
    $cases->exceptionMatrix(['upload'=>'12'],$name,\InvalidArgumentException::class);
    $cases->matrix([],$name);$cases->matrix(['upload'=>null],'nullable|'.$name);
    if($name==='digits_between')$cases->exceptionMatrix(['upload'=>'12'],$name.':1',\InvalidArgumentException::class);
    foreach (['2','2.0','-1','foo','2,3,ignored'] as $bound) {
        $rule=$name.':'.($name==='digits_between'?$bound.',3':$bound);
        $cases->matrix(['upload'=>'12'],$rule);$cases->matrix(['upload'=>'abc'],$rule);
    }
}
$cases->method='digitSizeClassification';
foreach (['digits:2','digits_between:1,3','min_digits:2','max_digits:2'] as $rule) foreach (['','numeric|','integer|'] as $prefix)
    $cases->matrix(['upload'=>'12'],$prefix.$rule.'|max:3');
$cases->method='digitWildcardMessages';
foreach (['digits:2','digits_between:1,3','min_digits:2','max_digits:2'] as $rule) {
    $name=explode(':',$rule)[0];
    $cases->scenario(['rows'=>[['code'=>'1'],['code'=>'1234'],['code'=>'ab'],['code'=>$file]]],['rows.*.code'=>$rule],
        ['rows.*.code'=>'Code :position'],[$name=>':attribute / :digits :min :max / :Digits :MIN :MAX']);
}
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages],
    JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
