<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeFieldEqualityCases extends FilePresenceCases
{
    protected function convert($value) {
        if ($value instanceof Stringable) return ['$stringable'=>(string)$value];
        return parent::convert($value);
    }
}
$methods=['testValidateSame','testValidateDifferent','testValidateConfirmed'];$declarations='';
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');
foreach ($methods as $method) {
    if (!preg_match('/    public function '.preg_quote($method,'/').'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $declarations.=$match[0]."\n";
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeFieldEquality extends NativeFieldEqualityCases {'.$declarations.'}');
$cases=new ReplayNativeFieldEquality;$cases->includeErrorKeys=true;$cases->messageRules=['same','different','confirmed','required','string'];
foreach ($methods as $method) { $cases->method=$method;$cases->$method(); }
$originalCount=count($cases->rows);
$cases->method='nativeStrictFieldEquality';
$values=[null,false,true,0,1,1.0,'1','01','foo','bar',[],['foo'],['foo','bar'],['a'=>1,'b'=>2],['b'=>2,'a'=>1]];
foreach ($values as $left) foreach ($values as $right) foreach (['same:other','different:other','confirmed','confirmed:other'] as $rule)
    $cases->matrix(['upload'=>$left,'other'=>$right,'upload_confirmation'=>$right],$rule);
$cases->method='nativeFieldEqualityMissingAndGuards';
foreach ([[],[null],[''],[' '],[0],[1],['foo'],[[]],[new Stringable('foo')]] as $state)
    foreach (['same:missing','different:missing','confirmed','confirmed:','confirmed:""','nullable|same:missing','sometimes|same:missing','bail|same:missing|string','same:other,second','different:other,second'] as $rule) {
        $input=['other'=>'bar','second'=>'foo'];if(count($state))$input['upload']=$state[0];$cases->matrix($input,$rule);
    }
$cases->method='nativeFieldEqualityParameterFailures';
foreach (['same','different'] as $rule) $cases->exceptionMatrix(['upload'=>'foo'],$rule,\InvalidArgumentException::class);
$cases->method='nativeStringableFieldIdentity';
foreach (['same:other','different:other','confirmed:other'] as $rule) {
    $cases->matrix(['upload'=>new Stringable('foo'),'other'=>'foo'],$rule);
    $cases->matrix(['upload'=>new Stringable('foo'),'other'=>new Stringable('foo')],$rule);
}
$cases->method='nativeFieldEqualityWildcardMessages';
$cases->scenario(['rows'=>[['value'=>'one','copy'=>'two'],['value'=>1,'copy'=>'1'],['value'=>null]]],['rows.*.value'=>'same:rows.*.copy|different:rows.*.copy'],['rows.*.value'=>'Value :position','rows.*.copy'=>'Copy :position'],['same'=>':attribute must match :other. (:values)','different'=>':attribute must differ from :other. (:values)']);
$cases->scenario(['rows'=>[['value'=>'one','value_confirmation'=>'one'],['value'=>'two','value_confirmation'=>'three']]],['rows.*.value'=>'confirmed'],['rows.*.value'=>'Value :position'],['confirmed'=>':attribute confirmation failed (:other).']);
$cases->method='nativeLiteralFieldEquality';
$cases->scenario(['literal.value'=>'one','literal.value_confirmation'=>'one','copy.value'=>'two'],['literal\\.value'=>'confirmed|different:copy\\.value'],[],[]);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
