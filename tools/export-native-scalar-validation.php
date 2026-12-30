<?php

namespace LaravelDotnetReference;

use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
$methods=['testValidateString','testValidateNumeric','testValidateNumericStrict','testValidateInteger','testValidateIntegerStrict','testValidateInt','testValidateDecimal'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php'); $body='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeScalar extends FilePresenceCases {'.$body.'}');
$names=['string','integer','numeric','decimal','gt','gte','lt','lte','min','max','size','between','array'];
$cases=new ReplayNativeScalar; $cases->includeErrorKeys=true;
$cases->messageRules=array_merge($cases->messageRules,$names);
foreach (['gt','gte','lt','lte','min','max','size','between'] as $name) foreach (['numeric','string','array','file'] as $type) $cases->messageRules[]=$name.'.'.$type;
foreach ($methods as $method) { $cases->method=$method; $cases->$method(); }
$originalCount=count($cases->rows);
$path=$argv[1].'/scalar-file.txt'; file_put_contents($path,str_repeat('x',2048));
$file=new UploadedFile($path,'scalar.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],[[]],[[1]],[false],[true],[0],[1],[-1],[0.0],[1.0],[1.25],['0'],['1'],['01'],['+1'],['1.0'],['1e2'],['1e1000'],['1e1001'],['-1.25'],['1.234'],['.25'],['1.'],["\v1"],["\f1"],["\t1\n"],['9223372036854775807'],['9223372036854775808'],['hello'],['é🙂'],[$file]];
$cases->method='nativeScalarTypes';
foreach ($states as $state) foreach (['string','integer','integer:strict','int','numeric','numeric:strict','decimal:0','decimal:2','decimal:0,2'] as $rule) {
    $data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$rule);
}
$cases->method='scalarGuards';
foreach ([[],[null],[''],[$file]] as $state) foreach (['string','integer','numeric','decimal:2'] as $rule) foreach (['nullable|','sometimes|','bail|'] as $prefix) {
    $data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$prefix.$rule.'|file');
}
$cases->method='nativeSizeClassification';
foreach (['1.234567890123456789012345678901','1e1000','1e-1000','9','12','word',[1,2],$file] as $value)
    foreach (['','numeric|','integer|','decimal:2|','array|','string|'] as $prefix)
        foreach (['min:2','max:10','size:2','between:2,10'] as $size) $cases->matrix(['upload'=>$value],$prefix.$size);
foreach (['1.234567890123456789012345678901','1.234567890123456789012345678902'] as $value)
    foreach (['min:1.234567890123456789012345678902','max:1.234567890123456789012345678901','size:1.234567890123456789012345678901'] as $rule)
        $cases->matrix(['upload'=>$value],'numeric|'.$rule);
foreach (['size:2|gte:other','gte:other|size:2','bail|size:3|gte:other'] as $rule) $cases->matrix(['upload'=>'10','other'=>'9'],$rule);
$cases->method='scalarRuleOrder';
foreach (['gt:rhs|min:10','min:10|gt:rhs'] as $rule) $cases->scenario(['lhs'=>'15','rhs'=>10],['lhs'=>$rule],[],[]);
$cases->method='nativeComparisons';
foreach ([null,false,true,0,1,1.0,'1','2','abc','abcd',[],[1],[1,2],$file] as $value)
    foreach ([[],[null],[false],[1],[1.0],['2'],['abc'],[[]],[[1]],[$file]] as $other)
        foreach (['gt','gte','lt','lte'] as $name) {
            $data=['upload'=>$value];if(count($other))$data['other']=$other[0];$cases->matrix($data,$name.':other');
        }
$cases->method='scalarParameters';
foreach (['decimal','gt','gte','lt','lte'] as $name) $cases->exceptionMatrix(['upload'=>'1'],$name,\InvalidArgumentException::class);
$cases->method='scalarWildcardMessages';
$cases->scenario(['rows'=>[['amount'=>'1.234','limit'=>'1.23'],['amount'=>'12.34','limit'=>'20']]],
    ['rows.*.amount'=>'decimal:2|lte:rows.*.limit|min:10'],['rows.*.amount'=>'Amount :position','rows.*.limit'=>'Limit'],
    ['decimal'=>':attribute needs :decimal places.','lte'=>['numeric'=>':attribute <= :value (:other).'],'min'=>['numeric'=>':attribute >= :min.']]);
foreach (['gt','gte','lt','lte'] as $name) $cases->scenario(['upload'=>$file,'other'=>$file],['upload'=>'file|'.$name.':other'],[],
    [$name=>['file'=>':attribute / :other / :value kilobytes']]);
foreach (['gt','gte','lt','lte'] as $name) $cases->scenario(['upload'=>'10','profile.limit'=>'10'],['upload'=>'numeric|'.$name.':profile\\.limit'],['profile.limit'=>'Limit'],
    [$name=>['numeric'=>':attribute / :other / :value']]);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages],
    JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
