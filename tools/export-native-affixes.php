<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeAffixCases extends FilePresenceCases
{
    protected function convert($value) {
        if ($value instanceof Stringable) return ['$stringable'=>(string)$value];
        if (is_float($value) && !is_finite($value)) return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
        if ($value instanceof \stdClass) return ['$object'=>true];
        return parent::convert($value);
    }
}
$methods=['testValidateStartsWith','testValidateEndsWith','testValidateDoesntStartWith','testValidateDoesntEndWith','testValidateStartsWithDoesNotThrowOnNonStringValue','testValidateEndsWithDoesNotThrowOnNonStringValue','testValidateDoesntStartWithDoesNotThrowOnNonStringValue','testValidateDoesntEndWithDoesNotThrowOnNonStringValue'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$declarations='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.preg_quote($method,'/').'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $declarations.=$match[0]."\n";
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeAffix extends NativeAffixCases {'.$declarations.'}');
$cases=new ReplayNativeAffix;$cases->includeErrorKeys=true;$cases->messageRules=['starts_with','ends_with','doesnt_start_with','doesnt_end_with','string','required'];
foreach ($methods as $method) {$cases->method=$method;$cases->$method();} $originalCount=count($cases->rows);
$path=$argv[1].'/affix-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'hello world',null,UPLOAD_ERR_OK,true);
$cases->method='nativeAffixTypesAndGuards';
$states=[[],[null],[''],[' '],[false],[true],[0],[123],[1.25],[1e14],[NAN],[INF],[-INF],[[]],[['hello world']],[new \stdClass],[$file],[new Stringable('hello world')],['hello world'],['Hello World'],['123'],['0']];
foreach ($states as $state) foreach (['starts_with','ends_with','doesnt_start_with','doesnt_end_with'] as $name)
    foreach ([':hello,world',':1,3',':',':""','',':NAN,INF,-INF'] as $parameters) {
        $input=[];if(count($state))$input['upload']=$state[0];$cases->matrix($input,$name.$parameters);
    }
$cases->method='nativeAffixGuardOrder';
foreach ([[],[null],[''],[' '],['hello world'],[123],[$file]] as $state) foreach (['nullable|starts_with:hello','sometimes|ends_with:world','bail|starts_with:hello|string','doesnt_start_with:hello|string'] as $rule) {
    $input=[];if(count($state))$input['upload']=$state[0];$cases->matrix($input,$rule);
}
$cases->method='nativeAffixCsvUnicode';
foreach (['foo,bar','f"o"o','é世界😀',"a\0b","a\nb",'a:values'] as $value) foreach (['starts_with:"foo,bar"','ends_with:"foo,bar"','starts_with:"f""o""o"','starts_with:é','ends_with:😀',"starts_with:a\0",'doesnt_end_with:b','doesnt_start_with:a'] as $rule) $cases->matrix(['upload'=>$value],$rule);
$cases->method='nativeAffixWildcardMessages';
$cases->scenario(['rows'=>[['value'=>'hello'],['value'=>'world'],['value'=>123]]],['rows.*.value'=>'starts_with:hello|doesnt_end_with:world'],['rows.*.value'=>'Value :position'],['starts_with'=>':attribute needs :values.','doesnt_end_with'=>':attribute excludes :values.'],['rows.1.value'=>['hello'=>'Greeting','world'=>'Planet']]);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'messages'=>$cases->messages,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
