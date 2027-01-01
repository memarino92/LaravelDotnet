<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['sqs-jobs']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
require __DIR__.'/sqs-boundary-doubles.php';
function jobObservation($value){if($value instanceof \Illuminate\Queue\Jobs\SqsJob)return['sqsJob'=>true];return is_array($value)?array_map(__NAMESPACE__.'\\jobObservation',$value):$value;}
class JobAssertions {
 public function assertSame($expected,$actual,$message=''){if($expected!==$actual)throw new \RuntimeException('Original same assertion failed. '.$message);$GLOBALS['assertions'][]=['same',jobObservation($actual)];}
 public function assertEquals($expected,$actual,$message=''){if($expected!=$actual)throw new \RuntimeException('Original equals assertion failed. '.$message);$GLOBALS['assertions'][]=['equals',jobObservation($actual)];}
 public function assertTrue($actual,$message=''){if($actual!==true)throw new \RuntimeException('Original true assertion failed. '.$message);$GLOBALS['assertions'][]=['true',true];}
}
class_alias(JobAssertions::class,'PHPUnit\Framework\TestCase');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');require $argv[1].'/QueueSqsJobTest.php';
$class=\Illuminate\Tests\Queue\QueueSqsJobTest::class;$cases=[];$inputs=null;
foreach(get_class_methods($class)as$method){if(!str_starts_with($method,'test'))continue;$assertions=[];SqsDoubles::$created=[];$test=new$class;(new \ReflectionMethod($class,'setUp'))->invoke($test);
 try{
  $read=fn($name)=>(new \ReflectionProperty($class,$name))->getValue($test);
  $inputs??=['queueUrl'=>$read('queueUrl'),'messageId'=>$read('mockedMessageId'),'receiptHandle'=>$read('mockedReceiptHandle'),'payload'=>$read('mockedPayload')];
  $test->$method();SqsDoubles::verifyAll();if($read('handler')->count()!==0)throw new \RuntimeException('Native SQS job SDK expectations were not exhausted.');$cases[]=['source'=>$method,'assertions'=>$assertions];
 }finally{\Illuminate\Container\Container::setInstance(null);}
}
if(count($cases)!==10)throw new \RuntimeException('Pinned SQS job class inventory changed.');
$pointerEdges=[];SqsDoubles::$created=[];
foreach(['','0',0,false,null,[],new \stdClass]as$value){
 $container=new SqsContainerDouble;$container->expects('make')->never();$body=json_encode(['@pointer'=>$value],JSON_THROW_ON_ERROR);$data=$read('mockedJobData');$data['Body']=$body;
 $job=new \Illuminate\Queue\Jobs\SqsJob($container,$read('mockedSqsClient'),$data,'connection-name',$inputs['queueUrl'],['enabled'=>true,'delete_after_processing'=>true]);
 if($job->getRawBody()!==$body)throw new \RuntimeException('Inactive pointer fetched cache.');$read('handler')->append(new \Aws\Result([]));$job->delete();$container->verify();$pointerEdges[]=['value'=>$value,'body'=>$body];
}
if($read('handler')->count()!==0)throw new \RuntimeException('Inactive-pointer SDK expectations were not exhausted.');
$data=$read('mockedJobData');$job=new \Illuminate\Queue\Jobs\SqsJob(new \Illuminate\Container\Container,$read('mockedSqsClient'),$data,'connection-name',$inputs['queueUrl']);$normalReads=[$job->getRawBody()];$data['Body']='{"job":"changed","data":[]}';(new \ReflectionProperty($job,'job'))->setValue($job,$data);$normalReads[]=$job->getRawBody();if($normalReads[1]!==$data['Body'])throw new \RuntimeException('Normal SQS bodies unexpectedly cached.');
file_put_contents($argv[2],json_encode(['reference'=>'All original QueueSqsJobTest methods unchanged with production SqsJob and AWS SDK MockHandler; strict configured cache/container boundaries; native identity assertions precede job-marker normalization; additional inactive-pointer and normal-body observations','remainingMethods'=>[],'inputs'=>$inputs,'cases'=>$cases,'pointerEdges'=>$pointerEdges,'normalReads'=>$normalReads],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
