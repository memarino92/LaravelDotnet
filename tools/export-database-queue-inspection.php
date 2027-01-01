<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['database-queue-inspection']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class Assertions {
 public function assertIsNumeric($actual){if(!is_numeric($actual))throw new \RuntimeException('Original numeric assertion failed.');$GLOBALS['assertions'][]=['numeric',true];}
 public function assertIsArray($actual){if(!is_array($actual))throw new \RuntimeException('Original array assertion failed.');$GLOBALS['assertions'][]=['array',true];}
 public function assertCount($expected,$actual){if(count($actual)!==$expected)throw new \RuntimeException('Original count assertion failed.');$GLOBALS['assertions'][]=['count',count($actual)];}
 public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Original true assertion failed.');$GLOBALS['assertions'][]=['true',true];}
 public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Original false assertion failed.');$GLOBALS['assertions'][]=['false',false];}
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original assertSame failed.');$GLOBALS['assertions'][]=['same',$actual];}
 public function assertEquals($expected,$actual,$message=''){if($expected!=$actual)throw new \RuntimeException('Original assertEquals failed. '.$message);$GLOBALS['assertions'][]=['equal',$actual];}
 public function assertNull($actual){if($actual!==null)throw new \RuntimeException('Original assertNull failed.');$GLOBALS['assertions'][]=['null',true];}
 public function assertNotNull($actual){if($actual===null)throw new \RuntimeException('Original assertNotNull failed.');$GLOBALS['assertions'][]=['notNull',true];}
 public function assertStringContainsString($expected,$actual){if(!str_contains($actual,$expected))throw new \RuntimeException('Original string assertion failed.');$GLOBALS['assertions'][]=['contains',$expected];}
 public function fail($message){throw new \RuntimeException($message);}
 public function assertInstanceOf($expected,$actual){if(!$actual instanceof $expected)throw new \RuntimeException('Original assertInstanceOf failed.');$GLOBALS['assertions'][]=['inspected',true];}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');
require $argv[1].'/Dispatchable.php';require $argv[1].'/QueueDatabaseQueueIntegrationTest.php';
$selected=['testPushProperlyPushesJobOntoDatabase','testBulkDefersAfterCommitJobsUntilTheTransactionCommits','testPushIncludesBatchIdInPayloadForBatchableJob','testPushUsesPropertiesDeclaredOnChildClassOverInheritedAttributes','testPushStillUsesAttributesDeclaredOnSameClassOverDefaultProperties','testDelayAttributeIsRespectedWhenBulkPushing','testCustomPayloadIsExposedOnInspectedJob','testJobPayloadIsAvailableOnEvents','testDelayedPushProperlyPushesJobOntoDatabase','testBulkBatchPushesOntoDatabase','testAvailableAndUnReservedJobsArePopped','testPoppedJobsIncrementAttempts','testJobIsNotFailedWhenReservingItThrowsAConcurrencyError','testJobIsFailedWhenReservingItThrowsAnotherError','testThatQueueCanBeCleared','testUnavailableJobsAreNotPopped','testThatReservedAndExpiredJobsArePopped','testThatReservedJobsAreNotPopped','testPendingJobs','testDelayedJobs','testReservedJobs','testAllPendingJobs','testAllDelayedJobs','testAllReservedJobs','testTotalSize','testTotalPendingSize','testTotalDelayedSize','testTotalReservedSize'];
$cases=[];$remaining=[];$class=\Illuminate\Tests\Queue\QueueDatabaseQueueIntegrationTest::class;
foreach(get_class_methods($class)as$method){
 if(!str_starts_with($method,'test'))continue;
 if(!in_array($method,$selected,true)){$remaining[]=$method;continue;}
 $datasets=[[]];
 if($method==='testPushProperlyPushesJobOntoDatabase'){
  \Illuminate\Support\Str::createUuidsUsing(fn()=>\Ramsey\Uuid\Uuid::fromString('00000000-0000-4000-8000-000000000001'));
  try{$datasets=$class::pushJobsDataProvider();}finally{\Illuminate\Support\Str::createUuidsNormally();}
 }
 foreach($datasets as$index=>$arguments){
  \Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');$assertions=[];$test=new$class;
  (new \ReflectionMethod($class,'setUp'))->invoke($test);$test->$method(...$arguments);
  $case=['source'=>$method,'assertions'=>$assertions];if($method==='testPushProperlyPushesJobOntoDatabase')$case['variant']=['object','closure','handler'][$index];
  $cases[]=$case;(new \ReflectionMethod($class,'tearDown'))->invoke($test);
 }

}
file_put_contents($argv[2],json_encode(['reference'=>'All original database queue integration methods and provider cases with native SQLite','remainingMethods'=>$remaining,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
