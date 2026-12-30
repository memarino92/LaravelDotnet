<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeMembershipCases extends FilePresenceCases
{
    protected function convert($value) {
        if (is_object($value) && method_exists($value,'__toString') && !$value instanceof UploadedFile) return ['$stringable'=>(string)$value];
        if (is_float($value) && !is_finite($value)) return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
        return parent::convert($value);
    }
}
$methods=['testValidateIn','testValidateNotIn'];$declarations='';
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');
foreach ($methods as $method) {
    if (!preg_match('/    public function '.preg_quote($method,'/').'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $declarations.=$match[0]."\n";
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeMembership extends NativeMembershipCases {'.$declarations.'}');
$cases=new ReplayNativeMembership;$cases->includeErrorKeys=true;$cases->messageRules=['in','not_in','array','list','required','alpha'];
foreach ($methods as $method) { $cases->method=$method;$cases->$method(); }
$originalCount=count($cases->rows);
$path=$argv[1].'/membership-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'foo',null,UPLOAD_ERR_OK,true);
$cases->method='nativeMembershipTypesAndGuards';
$states=[[],[null],[''],[' '],[false],[true],[0],[1],[1.0],[1.25],[NAN],[INF],[-INF],[[]],[['foo']],[['foo','bar']],[['foo',[]]],[[null,false,true,1]],[[['foo']]],[$file],['foo'],['bar'],['1'],['01'],['1.0'],['1e0']];
$rules=['in:foo,1','array|in:foo,1','list|in:foo,1','in:foo,1|array','nullable|in:foo,1','sometimes|in:foo,1','bail|in:foo,1|array','not_in:foo,1','array|not_in:foo,1','nullable|not_in:foo,1','sometimes|not_in:foo,1','in','not_in','in:','array|in:','not_in:', 'in:0,1,,NAN,INF,-INF','not_in:0,1,,NAN,INF,-INF'];
foreach ($states as $state) foreach ($rules as $rule) {
    $input=[];if(count($state))$input['upload']=$state[0];$cases->matrix($input,$rule);
}
$cases->method='nativeMembershipStringables';
foreach (['',' ','foo','bar','1','01','1.0','1e0'] as $text) foreach (['in:foo,1','not_in:foo,1','nullable|in:foo,1','array|in:foo,1','in:','not_in:'] as $rule) $cases->matrix(['upload'=>new Stringable($text)],$rule);
$cases->method='nativeMembershipNumericComparisons';
foreach (['0','-0','1','01','1.0','1e0','1e309','2e309','9007199254740992','9007199254740993','9223372036854775808','9223372036854775809','1.0000000000000000001','1.0000000000000000002'] as $value)
    foreach (['in:0,1,1e309,9007199254740992,9223372036854775808,1.0000000000000000001','not_in:0,1,1e309,9007199254740992,9223372036854775808,1.0000000000000000001'] as $rule) $cases->matrix(['upload'=>$value],$rule);
$cases->method='nativeMembershipMessages';
$cases->scenario(['rows'=>[['choice'=>'bar'],['choice'=>new Stringable('bar')],['choice'=>['foo','bar']]]],['rows.*.choice'=>'in:foo,1'],['rows.*.choice'=>'Choice :position'],['in'=>':attribute must be one of :values.'],['rows.0.choice'=>['foo'=>'First','1'=>'One']]);
$csv=array_map(fn($parameters)=>['parameters'=>$parameters,'values'=>str_getcsv($parameters,escape:'\\')],['',',','a,,b','"a,b",,"",*.age',',"a,b",','""','foo,','foo,,bar',"\"a,b\nc,d\",,"]);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'csv'=>$csv],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
