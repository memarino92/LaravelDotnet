<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeRegexCases extends FilePresenceCases
{
    protected function convert($value) {
        if(is_string($value)&&!mb_check_encoding($value,'UTF-8'))return ['$utf8Bytes'=>bin2hex($value)];
        if(is_float($value)&&!is_finite($value))return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
        if($value instanceof Stringable)return ['$stringable'=>(string)$value];
        if($value instanceof \stdClass)return ['$object'=>true];
        return parent::convert($value);
    }
}
$methods=['testValidateRegex','testValidateNotRegex'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$declarations='';
foreach($methods as $method) {
    if(!preg_match('/    public function '.preg_quote($method,'/').'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match))throw new \RuntimeException('Missing pinned method '.$method);
    $declarations.=$match[0]."\n";
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeRegex extends NativeRegexCases {'.$declarations.'}');
$cases=new ReplayNativeRegex;$cases->includeErrorKeys=true;$cases->messageRules=['regex','not_regex','required','string'];
foreach($methods as $method){$cases->method=$method;$cases->$method();}$originalCount=count($cases->rows);
// PHP warns for malformed patterns and returns false; validation must fail for both rules.
set_error_handler(function($severity,$message){if(str_starts_with($message,'preg_match():'))return true;return false;});
$path=$argv[1].'/regex-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'foo',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],[false],[true],[0],[12],[1.25],[1e14],[NAN],[INF],[-INF],[[]],[['foo']],[new \stdClass],[$file],[new Stringable('foo')],['foo'],['FOO'],['12'],['a,b'],['é'],['世界'],['😀'],["foo\xFF"],["a\nb"],["foo\n"],["foo\0bar"]];
$patterns=['/^foo$/','/^foo$/i','/foo|bar/','/^a,b$/','/^12$/','/^1\\.25$/','/^(NAN|INF|-INF)$/','/^.$/','/^.$/u','/^\\w+$/u','/^\\w+$/','/foo/u','/\\C/u','/foo/D','/foo/SX','{^foo$}i','(^foo$)','<foo>','[foo]','~f\\~oo~',' /foo/ i'."\n",'/^b/m','/a.b/s','/ f o o /x','/foo/A','/foo/U','/\\x{100}/','/\\x{100}/u','/k/iu','/k/iur','/(?<x>foo)|(?<x>bar)/J','/(?<x>foo)|(?<x>bar)/','/(?<=f)oo/','/(foo)\\1/','/foo\\Kbar/','/(?(DEFINE)(?<x>foo))(?&x)/','/(*LIMIT_MATCH=1)(a+)+$/','/[/','/foo/z','foo','/foo','/foo/'."\t",''];
$cases->method='nativeRegexTypesPatternsAndErrors';
foreach($states as $state)foreach(['regex','not_regex'] as $name)foreach($patterns as $pattern){
    $input=[];if(count($state))$input['upload']=$state[0];
    $cases->scenario($input,['upload'=>[$name.':'.$pattern]],[],[]);
}
$cases->method='nativeRegexMissingParameters';
foreach($states as $state)foreach(['regex','not_regex'] as $name){
    $input=[];if(count($state))$input['upload']=$state[0];
    if(count($state)&&(is_string($state[0])&&trim($state[0])!==''||is_numeric($state[0])))$cases->exceptionMatrix($input,$name,\InvalidArgumentException::class);
    else $cases->matrix($input,$name);
}
$cases->method='nativeRegexGuardOrder';
foreach($states as $state)foreach([['nullable','regex:/foo/'],['sometimes','not_regex:/foo/'],['bail','regex:/foo/','string'],['regex:/foo/','not_regex:/bar/']] as $rules){
    $input=[];if(count($state))$input['upload']=$state[0];$cases->scenario($input,['upload'=>$rules],[],[]);
}
$cases->method='nativeRegexWildcardMessages';
$cases->scenario(['rows'=>[['value'=>'foo'],['value'=>'bar'],['value'=>12]]],['rows.*.value'=>['Regex:/^(foo|baz)$/','NotRegex:/bar/']],['rows.*.value'=>'Value :position'],['regex'=>':attribute failed :input.','not_regex'=>':attribute excluded.']);
restore_error_handler();
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'messages'=>$cases->messages,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
