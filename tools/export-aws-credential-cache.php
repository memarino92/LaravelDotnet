<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['aws-credential-cache']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class CredentialAssertions {
 public function assertSame($expected,$actual,$message=''){if($expected!==$actual)throw new \RuntimeException('Original same assertion failed. '.$message);$GLOBALS['assertions'][]=['same',$actual];}
 public function assertNotSame($expected,$actual,$message=''){if($expected===$actual)throw new \RuntimeException('Original different assertion failed. '.$message);$GLOBALS['assertions'][]=['notSame',true];}
 public function assertInstanceOf($class,$actual,$message=''){if(!$actual instanceof $class)throw new \RuntimeException('Original instance assertion failed. '.$message);$GLOBALS['assertions'][]=['instanceOf',class_basename($actual)];}
 public function assertArrayNotHasKey($key,$actual,$message=''){if(array_key_exists($key,$actual))throw new \RuntimeException('Original missing-key assertion failed. '.$message);$GLOBALS['assertions'][]=['arrayNotHasKey',$key];}
 public function assertFalse($actual,$message=''){if($actual!==false)throw new \RuntimeException('Original false assertion failed. '.$message);$GLOBALS['assertions'][]=['false',false];}
 public function fail($message=''){throw new \RuntimeException('Original failure assertion: '.$message);}
}
class_alias(CredentialAssertions::class,'PHPUnit\Framework\TestCase');require $argv[1].'/QueueSqsConnectorTest.php';
$class=\Illuminate\Tests\Queue\QueueSqsConnectorTest::class;$cases=[];
foreach(get_class_methods($class)as$method){if(!str_starts_with($method,'test'))continue;$assertions=[];(new$class)->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];}
if(count($cases)!==15)throw new \RuntimeException('Pinned SQS connector inventory changed.');
$scopes=[];foreach([
 ['config'=>[],'environment'=>[]],
 ['config'=>['region'=>'us-east-2','prefix'=>'https://sqs.example/123','suffix'=>'-blue','credentials'=>['provider'=>'ecs']],'environment'=>['AWS_CONTAINER_CREDENTIALS_FULL_URI'=>'http://169.254.170.23/v1/credentials','AWS_CONTAINER_AUTHORIZATION_TOKEN_FILE'=>'/var/run/pod-token']],
]as$vector){foreach(['AWS_CONTAINER_CREDENTIALS_FULL_URI','AWS_CONTAINER_AUTHORIZATION_TOKEN_FILE']as$name){unset($_ENV[$name],$_SERVER[$name]);if(isset($vector['environment'][$name]))$_SERVER[$name]=$vector['environment'][$name];}$vector['key']=\Illuminate\Queue\Connectors\SqsConnector::credentialsCacheKey($vector['config']);$scopes[]=$vector;}
file_put_contents($argv[2],json_encode(['reference'=>'All original QueueSqsConnectorTest methods unchanged; production SqsConnector/AwsCredentialCache, array repositories/locks and SDK credentials/promises; fake credential providers only, no AWS calls; additional native identity-scope key vectors','remainingMethods'=>[],'cases'=>$cases,'keyScopes'=>$scopes],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
