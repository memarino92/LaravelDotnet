<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
if(\Composer\InstalledVersions::getPrettyVersion('aws/aws-sdk-php')!=='3.416.2')throw new \RuntimeException('Pinned AWS PHP SDK required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['dynamodb-failed-jobs']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
date_default_timezone_set('UTC');
eval('namespace Illuminate\Tests\Queue;function time(){return 1767225600;}');
function normalize($value){if(is_string($value)&&str_starts_with($value,'Exception:'))return'<exception>';if(is_object($value))$value=(array)$value;return is_array($value)?array_map(__NAMESPACE__.'\\normalize',$value):$value;}
class Assertions {
 public function assertEquals($expected,$actual){if($expected!=$actual)throw new \RuntimeException('Original DynamoDB equality assertion failed.');$GLOBALS['assertions'][]=['equals',normalize($actual)];}
 public function assertNull($actual){if($actual!==null)throw new \RuntimeException('Original DynamoDB null assertion failed.');$GLOBALS['assertions'][]=['null',true];}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');require $argv[1].'/DynamoDbFailedJobProviderTest.php';
$class=\Illuminate\Tests\Queue\DynamoDbFailedJobProviderTest::class;$cases=[];
foreach(get_class_methods($class)as$method){
 if(!str_starts_with($method,'test'))continue;
 \Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');\Carbon\CarbonImmutable::setTestNow('2026-01-01 00:00:00 UTC');
 \Illuminate\Support\Str::createUuidsUsing(fn()=>\Ramsey\Uuid\Uuid::fromString('00000000-0000-4000-8000-000000000001'));$assertions=[];
 try{(new$class)->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];}finally{\Illuminate\Support\Str::createUuidsNormally();}
}
$handler=new \Aws\MockHandler;$test=new$class;$client=(new \ReflectionMethod($class,'dynamoDbClient'))->invoke($test,$handler);$provider=new \Illuminate\Queue\Failed\DynamoDbFailedJobProvider($client,'application','table');
function item($id,$queue,$time){return['uuid'=>['S'=>$id],'connection'=>['S'=>'connection'],'queue'=>['S'=>$queue],'payload'=>['S'=>'payload'],'exception'=>['S'=>'exception'],'failed_at'=>['N'=>$time]];}
$items=[item('old','01','99'),item('new','1','1.0e2'),item('tie','other','100')];
$handler->append(new \Aws\Result(['Items'=>$items,'LastEvaluatedKey'=>['application'=>['S'=>'application'],'uuid'=>['S'=>'tie']]]));$ordered=array_values($provider->all());
$handler->append(new \Aws\Result(['Items'=>$items]));$ids=$provider->ids('1');$message=null;try{$provider->flush();}catch(\Exception$error){$message=$error->getMessage();}
\Illuminate\Support\Carbon::setTestNow();\Carbon\CarbonImmutable::setTestNow();
file_put_contents($argv[2],json_encode(['reference'=>'All original DynamoDbFailedJobProviderTest methods with actual pinned AWS SDK and MockHandler; UUID/time factories and test-namespace time() are deterministic; exception text normalized after original assertions; extra sequence observation normalizes numeric collection keys','remainingMethods'=>[],'cases'=>$cases,'edges'=>['items'=>$items,'ordered'=>$ordered,'ids'=>$ids,'flushMessage'=>$message,'countable'=>$provider instanceof \Illuminate\Queue\Failed\CountableFailedJobProvider,'prunable'=>$provider instanceof \Illuminate\Queue\Failed\PrunableFailedJobProvider]],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
