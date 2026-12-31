<?php

namespace LaravelDotnetReference;

use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
$methods=['testValidateArray','testValidateList','testValidateArrayKeys','testArrayKeysValidationPassedWhenHasKeys',
    'testArrayKeysValidationPassedWithPartialMatch','testArrayKeysValidationFailsWithMissingKey','testArrayKeysValidationFailsWithNotAnArray'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$body='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use Symfony\Component\HttpFoundation\File\File; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeArrays extends FilePresenceCases {'.$body.'}');
$cases=new ReplayNativeArrays;$cases->includeErrorKeys=true;
$cases->messageRules=array_merge($cases->messageRules,['array','list','array_keys','required_array_keys','in_array_keys','min.array','min.string']);
foreach($methods as $method){$cases->method=$method;$cases->$method();}$originalCount=count($cases->rows);
$path=$argv[1].'/arrays-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$rules=['array','list','array:0,1','array:name,photo','array_keys:0,1','array_keys:name,photo',
    'required_array_keys:0,1','required_array_keys:name,photo','in_array_keys:0,1','in_array_keys:name,photo'];
$states=[[],[null],[''],['x'],[false],[0],[[]],[[null,$file]],[[1=>null,2=>$file]],[[1=>$file,0=>null]],
    [['name'=>null,'photo'=>$file]],[['name'=>'x','admin'=>true]],[['a.b'=>null,'*'=>$file]],[['01'=>null,'1'=>$file]],[$file]];
$cases->method='nativeArrayTypes';
foreach($states as $state)foreach($rules as $rule){$data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$rule);}
$cases->method='arrayGuards';
foreach([[],[null],[''],[$file]] as $state)foreach(['list','array_keys:name','required_array_keys:name','in_array_keys:name'] as $rule)
    foreach(['nullable|','sometimes|','bail|'] as $prefix){$data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$prefix.$rule.'|file');}
$cases->method='arrayParameters';
$cases->exceptionMatrix(['upload'=>[]],'array_keys',\InvalidArgumentException::class);$cases->matrix([],'array_keys');
foreach(['required_array_keys','in_array_keys','list:ignored'] as $rule)foreach([[],[$file],['name'=>null]] as $value)$cases->matrix(['upload'=>$value],$rule);
foreach(['array_keys','required_array_keys','in_array_keys'] as $name)foreach(['a.b','*','01','0','1','"a,b"'] as $key)
    $cases->matrix(['upload'=>['a.b'=>null,'*'=>$file,'01'=>null,0=>$file,'a,b'=>null]],$name.':'.$key);
$cases->method='arraySizeClassification';
foreach(['list','array_keys:name','required_array_keys:name','in_array_keys:name'] as $rule)$cases->matrix(['upload'=>['name'=>$file]],$rule.'|min:2');
$cases->method='arrayProtectedKeys';
foreach(['a.b','*'] as $key)foreach(['array','array_keys','required_array_keys','in_array_keys'] as $name)$cases->matrix(['upload'=>[$key=>null]],$name.':'.$key);
$cases->method='arrayWildcardMessages';
foreach(['array_keys','required_array_keys','in_array_keys'] as $name)$cases->scenario(['rows'=>[['upload'=>['extra'=>null,'other'=>$file]],['upload'=>['allowed'=>$file]]]],
    ['rows.*.upload'=>$name.':allowed'],['rows.*.upload'=>'Group :position'],
    [$name=>':attribute / :values :Values :VALUES / :unexpected :Unexpected :UNEXPECTED'],
    ['rows.*.upload'=>['allowed'=>'allowed key','extra'=>'extra key','other'=>'other key']]);
$cases->scenario(['profile.files'=>['extra'=>$file]],['profile\\.files'=>'array_keys:allowed'],[],['array_keys'=>':unexpected :Unexpected :UNEXPECTED']);
$cases->method='arrayProtectedDiagnostics';
$cases->scenario(['upload'=>['a.b'=>null,'*'=>$file,'extra'=>null]],['upload'=>'array_keys:a.b'],[],
    ['array_keys'=>':unexpected / :Unexpected / :UNEXPECTED'],['upload'=>['a.b'=>'unused alias']]);
// Preserve the leaked protected keys, normalizing only the random identifier.
$hash=(new \ReflectionProperty(\Illuminate\Validation\Validator::class,'placeholderHash'))->getValue();
$normalize=function($value)use(&$normalize,$hash){return is_array($value)?array_map($normalize,$value):
    (is_string($value)?preg_replace('/(__(?:dot|asterisk)__)'.preg_quote($hash,'/').'/i','$1{placeholder}',$value):$value);};
foreach($cases->rows as &$row){if(isset($row['messages'])&&preg_match('/__(?:dot|asterisk)__'.preg_quote($hash,'/').'/i',json_encode($row['messages'])))$row['normalizeLiteralMarkers']=true;if(isset($row['messages']))$row['messages']=$normalize($row['messages']);if(isset($row['errorMap']))$row['errorMap']=$normalize($row['errorMap']);}unset($row);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages,
    'adaptations'=>['Unexpected-key diagnostics retain Laravel protected literal-key markers; only the process-specific marker identifier is normalized. Aliases for protected keys remain unused.']],
    JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
