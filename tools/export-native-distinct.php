<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeDistinctValidator extends RecordingValidator
{
    public function setData(array $data) { $this->originalData=$data; return parent::setData($data); }
}
class NativeDistinctCases extends FilePresenceCases
{
    private int $depth=0;
    private \SplObjectStorage $references;
    public array $binaryKeys=[];
    public function key($key) {
        if (!is_string($key) || mb_check_encoding($key,'UTF-8')) return $key;
        return implode('.',array_map(function($part) {
            if(mb_check_encoding($part,'UTF-8'))return $part;
            $alias='php-byte-key-'.bin2hex($part);$this->binaryKeys[$alias]=bin2hex($part);return $alias;
        },explode('.',$key)));
    }
    public function assertSame($expected,$actual) {
        if(is_bool($expected)) { if($expected)$this->assertTrue($actual);else $this->assertFalse($actual);return; }
        parent::assertSame($expected,$actual);
    }
    protected function convert($value) {
        if($this->depth++===0)$this->references=new \SplObjectStorage;
        try {
            if(is_string($value)&&!mb_check_encoding($value,'UTF-8'))return ['$utf8Bytes'=>bin2hex($value)];
            if(is_float($value)&&!is_finite($value))return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
            if(is_array($value)) { $result=[];foreach($value as $key=>$item)$result[$this->key($key)]=$this->convert($item);return $result; }
            if(is_object($value)) {
                if(isset($this->references[$value]))return ['$reference'=>$this->references[$value]];
                $id='object'.count($this->references);$this->references[$value]=$id;
                $data=$value instanceof Stringable?['$stringable'=>(string)$value]:($value instanceof \stdClass?['$object'=>true]:parent::convert($value));
                return ['$reference'=>$id,'$value'=>$data];
            }
            return parent::convert($value);
        } finally {$this->depth--;}
    }
}
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$body='';$methods=['testValidateDistinct','testValidateDistinctForTopLevelArrays'];
$GLOBALS['nativeDistinctFile']=$argv[1].'/distinct.txt';file_put_contents($GLOBALS['nativeDistinctFile'],'x');
foreach($methods as $method) {
    if(!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match))throw new \RuntimeException('Missing pinned method '.$method);
    $body.=str_replace('__FILE__','$GLOBALS["nativeDistinctFile"]',$match[0])."\n";
}
eval('namespace LaravelDotnetReference; use Symfony\Component\HttpFoundation\File\UploadedFile; use LaravelDotnetReference\NativeDistinctValidator as Validator; class ReplayNativeDistinct extends NativeDistinctCases {'.$body.'}');
$cases=new ReplayNativeDistinct;$cases->includeErrorKeys=true;$cases->messageRules=['distinct','nullable','array','required'];
// PHP intentionally casts empty array candidates to the literal 'Array' in ignore_case comparisons.
set_error_handler(static fn($severity,$message)=>$severity===E_WARNING && $message==='Array to string conversion');
foreach($methods as $method){$cases->method=$method;$cases->$method();}$originalCount=count($cases->rows);
$cases->method='nativeDistinctScalarPairs';$values=[null,false,true,0,1,1.0,1.25,'1','01','foo','FOO',[],['foo'],INF,NAN];
foreach($values as $first)foreach($values as $second)foreach(['distinct','distinct:strict','distinct:ignore_case'] as $rule)
    $cases->scenario(['items'=>[$first,$second]],['items.*'=>$rule],[],[]);
$cases->method='nativeDistinctSpecialScalars';
foreach([['INF',INF],['-INF',-INF],['NAN',NAN],['Array',[]],["A","a\n"],["caf\xE9","cafÉ"],["caf\xE9","caf\xE9"],["\xFF","ÿ"],["x\0","X\0"]] as $pair)
    foreach(['distinct','distinct:strict','distinct:ignore_case'] as $rule)$cases->scenario(['items'=>$pair],['items.*'=>$rule],[],[]);
$cases->method='nativeDistinctObjects';$file=new UploadedFile($GLOBALS['nativeDistinctFile'],'file.txt',null,UPLOAD_ERR_OK,true);$text=new Stringable('foo');
foreach([[$text,$text],[$text,new Stringable('foo')],[new Stringable('01'),new Stringable('1.0')],[$text,'foo'],[$file,$file],[$file,new UploadedFile($GLOBALS['nativeDistinctFile'],'other.txt',null,UPLOAD_ERR_OK,true)]] as $pair)
    foreach(['distinct','distinct:strict'] as $rule)$cases->scenario(['items'=>$pair],['items.*'=>$rule],[],[]);
$cases->method='nativeDistinctGuardsAndScopes';
foreach(['nullable|distinct','sometimes|distinct','bail|distinct|required','distinct:strict,ignore_case','distinct:IGNORE_CASE','distinct:ignore_case,unused'] as $rule)
    $cases->scenario(['items'=>['foo','FOO',null,'',' ']],['items.*'=>$rule],[],[]);
$cases->scenario(['rows'=>[['values'=>['a','b']],['values'=>['b','c']]]],['rows.*.values.*'=>'distinct'],[],[]);
$cases->method='nativeDistinctMessages';
$cases->scenario(['rows'=>[['code'=>'a'],['code'=>'A']]],['rows.*.code'=>'distinct:ignore_case'],['rows.*.code'=>'Code :position'],['distinct'=>':attribute is duplicated.']);
$normalize=function($value)use(&$normalize,$cases){
    if(is_array($value)){$result=[];foreach($value as $key=>$item)$result[$cases->key($key)]=$normalize($item);return $result;}
    return is_string($value)&&!mb_check_encoding($value,'UTF-8')?['$utf8Bytes'=>bin2hex($value)]:$value;
};
$conversionErrors=[];
foreach (['object'=>new \stdClass,'date'=>new \DateTime('2000-01-01')] as $kind=>$value) {
    $v=new NativeDistinctValidator($cases->getIlluminateArrayTranslator(),['items'=>['foo',$value]],['items.*'=>'distinct:ignore_case']);
    try {$v->passes();throw new \RuntimeException('Expected nonstringable conversion error.');}
    catch(\Error $error){$conversionErrors[]=['kind'=>$kind,'class'=>get_class($error),'message'=>$error->getMessage()];}
}
restore_error_handler();
$output=$normalize(['originalCount'=>$originalCount,'counts'=>$cases->counts,'messages'=>$cases->messages,'cases'=>$cases->rows]);$output['binaryKeyAliases']=$cases->binaryKeys;$output['conversionErrors']=$conversionErrors;
file_put_contents($argv[2],json_encode($output,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
