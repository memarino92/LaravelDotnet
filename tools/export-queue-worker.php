<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-worker']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
function normalize($value){return$value instanceof \Throwable?['exception'=>class_basename($value)]:$value;}
class Assertions {
 public static function expectException($class){$GLOBALS['expectedClass']=$class;}
 public static function expectExceptionMessage($message){$GLOBALS['expectedMessage']=$message;}
 public static function assertTrue($actual,$message=''){if($actual!==true)throw new \RuntimeException('Original true assertion failed. '.$message);$GLOBALS['assertions'][]=['true',true];}
 public static function assertFalse($actual,$message=''){if($actual!==false)throw new \RuntimeException('Original false assertion failed. '.$message);$GLOBALS['assertions'][]=['false',false];}
 public static function assertSame($expected,$actual,$message=''){if($expected!==$actual)throw new \RuntimeException('Original same assertion failed. '.$message);$GLOBALS['assertions'][]=['same',normalize($actual)];}
 public static function assertEquals($expected,$actual,$message=''){if($expected!=$actual)throw new \RuntimeException('Original equal assertion failed. '.$message);$GLOBALS['assertions'][]=['equal',normalize($actual)];}
 public static function assertNull($actual,$message=''){if($actual!==null)throw new \RuntimeException('Original null assertion failed. '.$message);$GLOBALS['assertions'][]=['null',true];}
 public static function assertCount($expected,$actual,$message=''){if(count($actual)!==$expected)throw new \RuntimeException('Original count assertion failed. '.$message);$GLOBALS['assertions'][]=['count',count($actual)];}
 public static function assertEmpty($actual,$message=''){if(!empty($actual))throw new \RuntimeException('Original empty assertion failed. '.$message);$GLOBALS['assertions'][]=['empty',true];}
 public static function assertContains($expected,$actual,$message=''){if(!in_array($expected,$actual,true))throw new \RuntimeException('Original contains assertion failed. '.$message);$GLOBALS['assertions'][]=['contains',true];}
 public static function assertInstanceOf($expected,$actual,$message=''){if(!$actual instanceof $expected)throw new \RuntimeException('Original instance assertion failed. '.$message);$GLOBALS['assertions'][]=['instance',class_basename($actual)];}
}
class_alias(Assertions::class,'PHPUnit\Framework\Assert');class_alias(Assertions::class,'PHPUnit\Framework\TestCase');class_alias(Assertions::class,'Illuminate\Testing\Assert');
eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');require $argv[1].'/helpers.php';require $argv[1].'/Handler.php';require $argv[1].'/QueueWorkerTest.php';
$selected=['testJobCanBeFired','testJobPoppingEvent','testJobCanBeFiredBasedOnPriority','testExceptionIsReportedIfConnectionThrowsExceptionOnJobPop','testWorkerSleepsWhenQueueIsEmpty','testJobIsReleasedOnException','testJobAttemptedEventIsDispatched','testJobIsFailedIfExceptionHandlerSaysItShouldntRetry','testExceptionIsNotReportedIfReportJobExceptionsIsDisabled','testJobIsNotReleasedIfItHasExceededMaxAttempts','testJobIsNotReleasedIfItHasExpired','testJobIsFailedIfItHasAlreadyExceededMaxAttempts','testJobIsFailedIfItHasAlreadyExpired','testJobBasedMaxRetries','testJobBasedFailedDelay','testJobDoesNotFireIfDeleted','testJobReleasedEventIsRaisedWhenJobReleasesItself','testJobReleasedEvent','testCrashesAreNotCountedUnlessTheJobCountsCrashesAsExceptions','testJobIsFailedIfTheWorkerDiedWhileProcessingItAndItHasExceededMaxExceptions','testAttemptsThatFinishDoNotLeaveTheirMarkerBehind'];
$lifecycle=['testWorkerCanWorkUntilQueueIsEmpty','testWorkerStopsWhenQueueIsEmptyForConfiguredSeconds','testWorkerResetsQueueEmptyTimerAfterProcessingJob','testWorkerStopsWhenMemoryExceeded','testWorkerMemoryExceededWhenMemoryIsZero','testWorkerMemoryExceededWhenMemoryGreaterThanZero','testWorkerMemoryExceededWhenMemoryIsNegative','testWorkerMemoryExceededWhenMemoryIsAPercentage','testJobRunsIfAppIsNotInMaintenanceMode','testWorkerStartingIsDispatched','testWorkerIdleIsDispatched','testWorkerStoppingIsDispatched','testWorkerStopsWithLostConnectionReason','testWorkerDoesNotStopOnLostConnectionWhenDisabled'];$selected=array_merge($selected,$lifecycle);
$callbacks=['testWorkerPicksJobUsingCustomCallbacks','testWorkerCanBeKilledUsingCustomCallback'];$selected=array_merge($selected,$callbacks);
$class=\Illuminate\Tests\Queue\QueueWorkerTest::class;$cases=[];$remaining=[];
foreach(get_class_methods($class)as$method){
 if(!str_starts_with($method,'test'))continue;if(!in_array($method,$selected,true)){$remaining[]=$method;continue;}
 \Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');$assertions=[];$expectedClass=null;$expectedMessage=null;$test=new$class;
 (new \ReflectionMethod($class,'setUp'))->invoke($test);$caught=null;
 try{$test->$method();}catch(\Throwable $error){if($expectedClass===null)throw$error;$caught=$error;}
 if($expectedClass!==null){if(!$caught instanceof $expectedClass||($expectedMessage!==null&&!str_contains($caught->getMessage(),$expectedMessage)))throw new \RuntimeException('Original exception expectation failed.');$assertions[]=['throws',class_basename($caught)];if($expectedMessage!==null)$assertions[]=['message',$caught->getMessage()];}
 $case=['source'=>$method,'assertions'=>$assertions];if(in_array($method,$lifecycle,true))$case['phase']='lifecycle';if(in_array($method,$callbacks,true))$case['phase']='callbacks';$cases[]=$case;(new \ReflectionMethod($class,'tearDown'))->invoke($test);
}
\Illuminate\Support\Carbon::setTestNow();
$patterns=[];foreach(token_get_all(file_get_contents(__DIR__.'/reference-validation/vendor/illuminate/database/LostConnectionDetector.php'))as$token)if(is_array($token)&&$token[0]===T_CONSTANT_ENCAPSED_STRING)$patterns[]=eval('return '.$token[1].';');
file_put_contents($argv[2],json_encode(['reference'=>'Original single-iteration worker tests and original native event/exception fakes; exception types normalized after assertions','remainingMethods'=>$remaining,'cases'=>$cases,'lostConnectionPatterns'=>$patterns],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
