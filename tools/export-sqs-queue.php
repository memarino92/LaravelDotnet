<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['sqs-queue']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
require $argv[1].'/Dispatchable.php';require $argv[1].'/Queueable.php';
class Assertions {
 public function assertSame($expected,$actual,$message=''){if($expected!==$actual)throw new \RuntimeException('Original same assertion failed. '.$message);$GLOBALS['assertions'][]=['same',$actual];}
 public function assertEquals($expected,$actual,$message=''){if($expected!=$actual)throw new \RuntimeException('Original equals assertion failed. '.$message);$GLOBALS['assertions'][]=['equals',$actual];}
 public function assertInstanceOf($class,$actual,$message=''){if(!$actual instanceof $class)throw new \RuntimeException('Original instance assertion failed. '.$message);$GLOBALS['assertions'][]=['instanceOf',class_basename($actual)];}
 public function assertNull($actual,$message=''){if($actual!==null)throw new \RuntimeException('Original null assertion failed. '.$message);$GLOBALS['assertions'][]=['null',null];}
 public function assertTrue($actual,$message=''){if($actual!==true)throw new \RuntimeException('Original true assertion failed. '.$message);$GLOBALS['assertions'][]=['true',true];}
 public function assertNotFalse($actual,$message=''){if($actual===false)throw new \RuntimeException('Original not-false assertion failed. '.$message);$GLOBALS['assertions'][]=['notFalse',$actual];}
 public function assertNotEmpty($actual,$message=''){if(empty($actual))throw new \RuntimeException('Original nonempty assertion failed. '.$message);$GLOBALS['assertions'][]=['notEmpty',true];}
 public function status(){return new class {public function isSuccess(){return true;}};}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');require $argv[1].'/QueueSqsQueueTest.php';
$class=\Illuminate\Tests\Queue\QueueSqsQueueTest::class;
$selected=['testPopProperlyPopsJobOffOfSqs','testPopProperlyHandlesEmptyMessage','testSizeProperlyReadsSqsQueueSize','testPendingSizeProperlyReadsSqsQueuePendingSize','testDelayedSizeProperlyReadsSqsQueueDelayedSize','testReservedSizeProperlyReadsSqsQueueReservedSize','testGetQueueProperlyResolvesUrlWithPrefix','testGetQueueProperlyResolvesFifoUrlWithPrefix','testGetQueueProperlyResolvesUrlWithoutPrefix','testGetQueueProperlyResolvesFifoUrlWithoutPrefix','testGetQueueProperlyResolvesUrlWithSuffix','testGetQueueProperlyResolvesFifoUrlWithSuffix','testForwardedQueueNameIsUsedWhenPushing','testGetQueueEnsuresTheQueueIsOnlySuffixedOnce','testGetFifoQueueEnsuresTheQueueIsOnlySuffixedOnce','testBulkDoesNothingWithEmptyInput','testPopPassesOverflowStorageOptionsToJob'];
$selected=array_merge($selected,['testBulkChunksAtTenMessagesPerBatch','testBulkChunksWhenCumulativePayloadSizeExceedsLimit','testBulkSendsFifoBatchesSequentiallyUsingTheQueueNameForMessageGroups']);
$cases=[];foreach($selected as$method){$assertions=[];$test=new$class;(new \ReflectionMethod($class,'setUp'))->invoke($test);try{$test->$method();(new \ReflectionMethod($class,'assertEverySqsCommandWasSent'))->invoke($test);$cases[]=['source'=>$method,'assertions'=>$assertions];}finally{\Illuminate\Container\Container::setInstance(null);\Illuminate\Support\Carbon::setTestNow();}}
$all=array_values(array_filter(get_class_methods($class),fn($method)=>str_starts_with($method,'test')));$remaining=array_values(array_diff($all,$selected));
file_put_contents($argv[2],json_encode(['reference'=>'Selected original QueueSqsQueueTest methods unchanged; real production SqsQueue/SqsJob and AWS SDK MockHandler verify exact commands/parameters and exhaust all expectations without network requests; original assertions execute before recording','selectedMethods'=>$selected,'remainingMethods'=>$remaining,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
