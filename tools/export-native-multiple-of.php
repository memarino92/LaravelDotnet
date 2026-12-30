<?php

namespace LaravelDotnetReference;

use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeMultipleCases extends FilePresenceCases
{
    public function assertSame($expected,$actual) {
        if(is_bool($expected)) {
            if($expected)parent::assertTrue($actual);else parent::assertFalse($actual);
        } else parent::assertSame($expected,$actual);
    }
}
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$body='';
foreach (['testValidateMultipleOf','multipleOfDataProvider'] as $method) {
    if (!preg_match('/    public (?:static )?function '.$method.'\([^)]*\)\s*\{.*?(?=\n    (?:public|protected) (?:static )?function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeMultiple extends NativeMultipleCases {'.$body.'}');
$cases=new ReplayNativeMultiple;$cases->includeErrorKeys=true;
$cases->messageRules=array_merge($cases->messageRules,['multiple_of','numeric','max.string','max.numeric']);
$cases->method='testValidateMultipleOf';
foreach (ReplayNativeMultiple::multipleOfDataProvider() as $arguments) $cases->testValidateMultipleOf(...$arguments);
$originalCount=count($cases->rows);
$path=$argv[1].'/multiple-empty.txt';file_put_contents($path,'');
$file=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$cases->method='nativeMultipleTypes';
foreach ([null,false,true,0,12,-12,0.0,12.0,10.5,'0','12','12.3','10.5','0.9','0.75','1e3','1e1000','1e1001','1e-1000',"\v12","\f12"," 12\n",'foo',[],['12'],$file] as $value)
    foreach (['0','3','-3','0.3','-0.3','0.05','1e1000','1e-1000','foo',''] as $divisor) $cases->matrix(['upload'=>$value],'multiple_of:'.$divisor);
$cases->method='multiplePrecision';
foreach (['123456789012345678901234567890.123456789','123456789012345678901234567890.123456788','0.000000000000000000000000000001','-0.000000000000000000000000000003'] as $value)
    foreach (['0.000000001','0.000000000000000000000000000003','3','-3'] as $divisor) $cases->matrix(['upload'=>$value],'multiple_of:'.$divisor);
$cases->method='multipleGuards';
foreach ([[],[null],[''],[$file]] as $state) foreach (['nullable|','sometimes|','bail|'] as $prefix) {
    $data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$prefix.'multiple_of:3|file');
}
$cases->method='multipleParameters';
$cases->exceptionMatrix(['upload'=>'12'],'multiple_of',\InvalidArgumentException::class);
$cases->matrix([],'multiple_of');$cases->matrix(['upload'=>null],'nullable|multiple_of');
$cases->matrix(['upload'=>'12'],'multiple_of:3,ignored');$cases->matrix(['upload'=>'13'],'multiple_of:3,ignored');
$cases->matrix(['upload'=>'12'],'multiple_of:3|max:3');$cases->matrix(['upload'=>'12'],'numeric|multiple_of:3|max:3');
$cases->method='multipleWildcardMessages';
$cases->scenario(['rows'=>[['quantity'=>'0.9'],['quantity'=>'1'],['quantity'=>$file]]],['rows.*.quantity'=>'multiple_of:0.3'],
    ['rows.*.quantity'=>'Quantity :position'],['multiple_of'=>':attribute / :value :Value :VALUE']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages],
    JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
