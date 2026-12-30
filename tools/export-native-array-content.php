<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeArrayContentCases extends FilePresenceCases
{
    protected function convert($value) {
        if ($value instanceof Stringable) return ['$stringable'=>(string)$value];
        if (is_float($value) && !is_finite($value)) return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
        if ($value instanceof \stdClass) return ['$object'=>true];
        return parent::convert($value);
    }
}
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$method='testValidateContains';
if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeArrayContent extends NativeArrayContentCases {'.$match[0].'}');
$cases=new ReplayNativeArrayContent;$cases->includeErrorKeys=true;$cases->messageRules=['contains','doesnt_contain','array','required'];$cases->method=$method;$cases->$method();$originalCount=count($cases->rows);
$path=$argv[1].'/content-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'foo',null,UPLOAD_ERR_OK,true);
$cases->method='nativeArrayContentTypes';
$states=[[],[null],[''],[' '],[false],[true],[0],[1],[[]],[['foo']],[['foo','bar']],[[null]],[[false]],[[true]],[[0]],[[1]],[[1.0]],[[1.25]],[['01']],[['1e0']],[[[]]],[[['foo']]],[[NAN]],[[INF]],[[-INF]],[[$file]],[[new \stdClass]],['foo'],[$file]];
$rules=['contains:foo','contains:foo,bar','contains:1','contains:0','contains','contains:','contains:""','contains:NAN,INF,-INF','contains:NAN','contains:INF','contains:-INF','doesnt_contain:foo','doesnt_contain:1','doesnt_contain:0','doesnt_contain','doesnt_contain:','doesnt_contain:""','doesnt_contain:NAN,INF,-INF','nullable|contains:foo','sometimes|contains:foo','bail|contains:foo|array'];
foreach ($states as $state) foreach ($rules as $rule) {
    $input=[];if(count($state))$input['upload']=$state[0];$cases->matrix($input,$rule);
}
$cases->method='nativeArrayContentStringables';
foreach (['',' ','foo','1','01','1.0','1e0'] as $text) foreach (['contains:foo','contains:1','contains:','contains:""','doesnt_contain:foo','doesnt_contain:1','doesnt_contain:','doesnt_contain:""'] as $rule)
    $cases->matrix(['upload'=>[new Stringable($text)]],$rule);
$cases->method='nativeArrayContentCsv';
foreach ([['foo,bar'],['f"o"o'],['foo','bar'],[''],[null,false],['1','01']] as $value) foreach (['contains:"foo,bar"','doesnt_contain:"foo,bar"','contains:"f""o""o"','doesnt_contain:"f""o""o"','contains:foo,,bar','doesnt_contain:foo,,bar'] as $rule) $cases->matrix(['upload'=>$value],$rule);
$cases->method='nativeArrayContentMessages';
$cases->scenario(['rows'=>[['values'=>['foo']],['values'=>['bar']],['values'=>[new Stringable('foo')]],['values'=>[$file]]]],['rows.*.values'=>'contains:foo|doesnt_contain:bar'],['rows.*.values'=>'Choices :position'],['contains'=>':attribute needs a value (:values).','doesnt_contain'=>':attribute excludes :values.'],['rows.1.values'=>['bar'=>'Blocked']]);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
