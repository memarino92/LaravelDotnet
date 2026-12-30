<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeReferenceMembershipCases extends FilePresenceCases
{
    protected function convert($value) {
        if ($value instanceof Stringable) return ['$stringable'=>(string)$value];
        return parent::convert($value);
    }
}
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$method='testValidateInArray';
if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeReferenceMembership extends NativeReferenceMembershipCases {'.$match[0].'}');
$cases=new ReplayNativeReferenceMembership;$cases->includeErrorKeys=true;$cases->messageRules=['in_array','required','string'];$cases->method=$method;$cases->$method();
$v=RecordingValidator::$last;$cases->assertFalse($v->passes());$originalCount=count($cases->rows);
$cases->method='nativeReferenceMembershipTypes';
$values=[null,false,true,0,1,1.0,'1','01','foo',[],['foo'],['foo','bar']];
foreach ($values as $value) foreach ($values as $candidate) foreach (['in_array:allowed.*','in_array:allowed'] as $rule) $cases->matrix(['upload'=>$value,'allowed'=>[$candidate]],$rule);
$cases->method='nativeReferenceMembershipGuards';
foreach ([[],[null],[''],[' '],[1],['foo'],[[]]] as $state) foreach (['in_array:missing.*','nullable|in_array:missing.*','sometimes|in_array:missing.*','bail|in_array:missing.*|string','in_array:allowed.*,ignored'] as $rule) {
    $input=['allowed'=>['foo']];if(count($state))$input['upload']=$state[0];$cases->matrix($input,$rule);
}
$cases->method='nativeReferenceMembershipParameters';$cases->exceptionMatrix(['upload'=>'foo'],'in_array',\InvalidArgumentException::class);
$cases->method='nativeReferenceMembershipStringables';
foreach (['in_array:allowed.*','in_array:allowed'] as $rule) {
    $cases->matrix(['upload'=>new Stringable('foo'),'allowed'=>[new Stringable('foo')]],$rule);
    $cases->matrix(['upload'=>new Stringable('foo'),'allowed'=>['foo']],$rule);
}
$cases->method='nativeReferenceMembershipPatterns';
foreach (['allowed.*.id','allowed','allowed.*','allowed*.*','*.*.id','missing.*','allowed\\.values.*','allowed.\\*'] as $reference)
    foreach ([1,2,'1',[]] as $value) $cases->matrix(['upload'=>$value,'allowed'=>[['id'=>1],['nested'=>['id'=>2]],'*'=>1],'allowed_extra'=>[2],'allowed.values'=>[1]],'in_array:'.$reference);
$cases->method='nativeReferenceMembershipWildcardMessages';
$cases->scenario(['rows'=>[['value'=>1],['value'=>3]],'allowed'=>[1,2]],['rows.*.value'=>'in_array:allowed.*'],['rows.*.value'=>'Choice :position','allowed.*'=>'Allowed :position'],['in_array'=>':attribute must exist in :other. (:values)']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'messages'=>$cases->messages,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
