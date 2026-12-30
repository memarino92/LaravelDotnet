<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeJsonCases extends FilePresenceCases
{
    protected function convert($value) {
        if($value instanceof Stringable)return ['$stringable'=>(string)$value];
        if(is_float($value)&&!is_finite($value))return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
        if($value instanceof \stdClass)return ['$object'=>true];
        return parent::convert($value);
    }
}
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$method='testValidateJson';
if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
eval('namespace LaravelDotnetReference; use Illuminate\Support\Stringable; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeJson extends NativeJsonCases {'.$match[0].'}');
$cases=new ReplayNativeJson;$cases->includeErrorKeys=true;
$cases->messageRules=array_merge($cases->messageRules,['json','string','numeric']);
$cases->method=$method;$cases->$method();$originalCount=count($cases->rows);
$path=$argv[1].'/json-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$cases->method='nativeJsonTypes';
$states=[[],[null],[''],[' '],[false],[true],[0],[1],[1.25],[1e14],[NAN],[INF],[-INF],[[]],[['x']],[new \stdClass],[$file],
    ['[]'],['{}'],['null'],['true'],['false'],['1.25'],['"text"'],['[1,null,true]'],['{"x":1,"x":2}'],['NaN'],['[1,]'],['/*x*/[]'],['{}[]'],['"\\uD800"'],['"\\uD83D\\uDE00"']];
foreach($states as $state)foreach(['json','nullable|json','sometimes|json','bail|json|string'] as $rule){
    $data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$rule);
}
$cases->method='nativeStringableJson';
foreach(['',' ','[]','{}','true','bad','[1,]','"\\uD800"'] as $text)foreach(['json','nullable|json','json|string','bail|json|string'] as $rule)
    $cases->matrix(['upload'=>new Stringable($text)],$rule);
$cases->method='nativeJsonDepth';
foreach([510,511,512,513] as $depth)$cases->matrix(['upload'=>str_repeat('[',$depth).'0'.str_repeat(']',$depth)],'json');
$cases->method='nativeNonfiniteNumbers';
foreach([NAN,INF,-INF] as $value)foreach(['numeric','json|numeric','numeric:strict|json'] as $rule)$cases->matrix(['upload'=>$value],$rule);
$cases->method='jsonWildcardMessages';
$cases->scenario(['rows'=>[['metadata'=>'[]'],['metadata'=>'bad'],['metadata'=>new Stringable('bad')],['metadata'=>$file]]],
    ['rows.*.metadata'=>'json'],['rows.*.metadata'=>'Metadata :position'],['json'=>':attribute contains invalid JSON.']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],
    JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
