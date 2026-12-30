<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeTextCases extends FilePresenceCases
{
    protected function convert($value) {
        if($value instanceof Stringable)return ['$stringable'=>(string)$value];
        if(is_float($value)&&!is_finite($value))return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
        return parent::convert($value);
    }
}
$methods=['testLowercase','testUppercase','testValidateLowercaseDoesNotThrowOnNonStringValue','testValidateUppercaseDoesNotThrowOnNonStringValue',
    'testValidateAsciiDoesNotThrowOnNonStringValue','testValidateBase64DoesNotThrowOnNonStringValue','testValidateBase64',
    'testValidateAlpha','testValidateAlphaNum','testValidateAlphaDash','testValidateAlphaWithAsciiOption','testValidateAlphaNumWithAsciiOption','testValidateAlphaDashWithAsciiOption'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$body='';
foreach($methods as $method){
    if (!preg_match('/    public function '.$method.'\(\)(?:\s*:\s*void)?\s*\{.*?(?=\n    (?:public|protected) function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeText extends NativeTextCases {'.$body.'}');
$names=['ascii','alpha','alpha_num','alpha_dash','lowercase','uppercase','base64'];
$cases=new ReplayNativeText;$cases->includeErrorKeys=true;$cases->messageRules=array_merge($cases->messageRules,$names);
foreach($methods as $method){$cases->method=$method;$cases->$method();}$originalCount=count($cases->rows);
$path=$argv[1].'/text-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],[false],[true],[123],[-123],[1.25],[NAN],[INF],[-INF],[[]],[['abc']],[$file],[new Stringable('abc')],
    ['abc'],['ABC'],['AbC'],['abc123'],['abc-_'],['é'],['नमस्कार'],['٧٨٩'],['ß'],['ẞ'],['İ'],['ǅ'],["\u{1C89}"],["e\u{0301}"],
    ['❤'],["abc\n"],["\0"],['YQ=='],['YR=='],['YQ'],['YQ== '],['TGFyYXZlbA==']];
$cases->method='nativeTextTypes';
foreach($states as $state)foreach(array_merge($names,['alpha:ascii','alpha_num:ascii','alpha_dash:ascii']) as $rule){
    $data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$rule);
}
$cases->method='textGuards';
foreach([[],[null],[''],[$file]] as $state)foreach($names as $rule)foreach(['nullable|','sometimes|','bail|'] as $prefix){
    $data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$prefix.$rule.'|file');
}
$cases->method='textParameters';
foreach(['alpha','alpha_num','alpha_dash'] as $name)foreach(['ascii','ASCII','ascii,ignored','ignored,ascii'] as $option)
    $cases->matrix(['upload'=>'é'],$name.':'.$option);
$cases->method='textWildcardMessages';
foreach($names as $name)$cases->scenario(['rows'=>[['text'=>'Ab c'],['text'=>$file]]],['rows.*.text'=>$name],
    ['rows.*.text'=>'Text :position'],[$name=>':attribute failed '.$name.'.']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages,
    'nonfiniteText'=>array_map(fn($value)=>['value'=>['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')],'text'=>(string)$value],[NAN,INF,-INF])],
    JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
