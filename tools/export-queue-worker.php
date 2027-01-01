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
// Windows adapter models only signal registration/alarm arming; original tests invoke callbacks directly.
if(!extension_loaded('pcntl')){
 define('SIGALRM',14);define('SIG_DFL',0);
 eval('namespace Illuminate\Queue; function pcntl_signal($signal,$handler){$GLOBALS["queueSignals"][$signal]=$handler;return true;} function pcntl_alarm($seconds){$GLOBALS["queueAlarm"]=$seconds;return 0;}');
 eval('namespace Illuminate\Tests\Queue; function pcntl_signal_get_handler($signal){return $GLOBALS["queueSignals"][$signal];} function pcntl_signal($signal,$handler){return \Illuminate\Queue\pcntl_signal($signal,$handler);}');
}
eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');require $argv[1].'/helpers.php';require $argv[1].'/Handler.php';require $argv[1].'/QueueWorkerTest.php';
class HandlerGetterExpectation extends \Illuminate\Queue\CallQueuedHandler {
 private bool $expected=false;private int $calls=0;
 public function __construct(){}
 public function expects($method){if($method!=='getRunningCommand'||$this->expected)throw new \RuntimeException('Unsupported native double expectation.');$this->expected=true;return$this;}
 public function returns($value){$this->runningCommand=$value;return$this;}
 public function getRunningCommand(){$this->calls++;return parent::getRunningCommand();}
 public function verify(){if(!$this->expected||$this->calls!==1)throw new \RuntimeException('Native handler getter expectation failed.');}
}
class GetterDoubles {
 public static array $created=[];
 public static function for($class){if($class!==\Illuminate\Queue\CallQueuedHandler::class)throw new \RuntimeException('Unsupported native double type.');return self::$created[]=new HandlerGetterExpectation;}
}
class_alias(GetterDoubles::class,'JMac\Testing\Double');
$selected=['testJobCanBeFired','testJobPoppingEvent','testJobCanBeFiredBasedOnPriority','testExceptionIsReportedIfConnectionThrowsExceptionOnJobPop','testWorkerSleepsWhenQueueIsEmpty','testJobIsReleasedOnException','testJobAttemptedEventIsDispatched','testJobIsFailedIfExceptionHandlerSaysItShouldntRetry','testExceptionIsNotReportedIfReportJobExceptionsIsDisabled','testJobIsNotReleasedIfItHasExceededMaxAttempts','testJobIsNotReleasedIfItHasExpired','testJobIsFailedIfItHasAlreadyExceededMaxAttempts','testJobIsFailedIfItHasAlreadyExpired','testJobBasedMaxRetries','testJobBasedFailedDelay','testJobDoesNotFireIfDeleted','testJobReleasedEventIsRaisedWhenJobReleasesItself','testJobReleasedEvent','testCrashesAreNotCountedUnlessTheJobCountsCrashesAsExceptions','testJobIsFailedIfTheWorkerDiedWhileProcessingItAndItHasExceededMaxExceptions','testAttemptsThatFinishDoNotLeaveTheirMarkerBehind'];
$lifecycle=['testWorkerCanWorkUntilQueueIsEmpty','testWorkerStopsWhenQueueIsEmptyForConfiguredSeconds','testWorkerResetsQueueEmptyTimerAfterProcessingJob','testWorkerStopsWhenMemoryExceeded','testWorkerMemoryExceededWhenMemoryIsZero','testWorkerMemoryExceededWhenMemoryGreaterThanZero','testWorkerMemoryExceededWhenMemoryIsNegative','testWorkerMemoryExceededWhenMemoryIsAPercentage','testJobRunsIfAppIsNotInMaintenanceMode','testWorkerStartingIsDispatched','testWorkerIdleIsDispatched','testWorkerStoppingIsDispatched','testWorkerStopsWithLostConnectionReason','testWorkerDoesNotStopOnLostConnectionWhenDisabled'];$selected=array_merge($selected,$lifecycle);
$callbacks=['testWorkerPicksJobUsingCustomCallbacks','testWorkerCanBeKilledUsingCustomCallback'];$selected=array_merge($selected,$callbacks);
$interruption=['testInterruptibleJobIsNotifiedOnSignal','testJobInterruptedEventIsDispatchedForInterruptibleJobs'];$selected=array_merge($selected,$interruption);
$timeouts=['testInterruptibleJobIsNotifiedWhenTheJobTimesOut','testTimeoutIsStillHandledWhenNotifyingTheJobFails'];$selected=array_merge($selected,$timeouts);
$class=\Illuminate\Tests\Queue\QueueWorkerTest::class;$cases=[];$remaining=[];
foreach(get_class_methods($class)as$method){
 if(!str_starts_with($method,'test'))continue;if(!in_array($method,$selected,true)){$remaining[]=$method;continue;}
 \Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');$assertions=[];$expectedClass=null;$expectedMessage=null;GetterDoubles::$created=[];$test=new$class;
 (new \ReflectionMethod($class,'setUp'))->invoke($test);$caught=null;
 try{$test->$method();}catch(\Throwable $error){if($expectedClass===null)throw$error;$caught=$error;}
 if($expectedClass!==null){if(!$caught instanceof $expectedClass||($expectedMessage!==null&&!str_contains($caught->getMessage(),$expectedMessage)))throw new \RuntimeException('Original exception expectation failed.');$assertions[]=['throws',class_basename($caught)];if($expectedMessage!==null)$assertions[]=['message',$caught->getMessage()];}
 foreach(GetterDoubles::$created as$double)$double->verify();
 $case=['source'=>$method,'assertions'=>$assertions];if(in_array($method,$lifecycle,true))$case['phase']='lifecycle';if(in_array($method,$callbacks,true))$case['phase']='callbacks';if(in_array($method,$interruption,true))$case['phase']='interruption';if(in_array($method,$timeouts,true))$case['phase']='timeouts';$cases[]=$case;(new \ReflectionMethod($class,'tearDown'))->invoke($test);
}
\Illuminate\Support\Carbon::setTestNow();
$patterns=[];foreach(token_get_all(file_get_contents(__DIR__.'/reference-validation/vendor/illuminate/database/LostConnectionDetector.php'))as$token)if(is_array($token)&&$token[0]===T_CONSTANT_ENCAPSED_STRING)$patterns[]=eval('return '.$token[1].';');
file_put_contents($argv[2],json_encode(['reference'=>'Original worker methods and native event/exception fakes; handler getter double uses production getter and verifies one call; timeout tests use deterministic signal registration on Windows (no OS signal delivery); exceptions normalized after assertions','remainingMethods'=>$remaining,'cases'=>$cases,'lostConnectionPatterns'=>$patterns],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
