<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queued-listeners']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class Assertions {
 public static function assertTrue($value,$message=''){if($value!==true)throw new \RuntimeException('Original true assertion failed. '.$message);$GLOBALS['assertions'][]=['true',true];}
 public static function assertCount($count,$value,$message=''){if(count($value)!==$count)throw new \RuntimeException('Original count assertion failed. '.$message);$GLOBALS['assertions'][]=['count',count($value)];}
 public static function assertSame($expected,$actual,$message=''){if($expected!==$actual)throw new \RuntimeException('Original same assertion failed. '.$message);$GLOBALS['assertions'][]=['same',$actual];}
 public static function assertEmpty($actual,$message=''){if(!empty($actual))throw new \RuntimeException('Original empty assertion failed. '.$message);$GLOBALS['assertions'][]=['empty',true];}
 public static function assertNull($actual,$message=''){if($actual!==null)throw new \RuntimeException('Original null assertion failed. '.$message);$GLOBALS['assertions'][]=['null',true];}
 public static function expectException($class){$GLOBALS['expectedClass']=$class;}
 public static function expectExceptionMessage($message){$GLOBALS['expectedMessage']=$message;}
 public static function once(){return new ListenerOnce;}
 public static function isInstanceOf($class){return ListenerArgument::type($class);}
 public static function createMock($class){return ListenerLockDoubles::for($class);}
}
class_alias(Assertions::class,'PHPUnit\Framework\Assert');
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');
eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
require __DIR__.'/queued-listener-lock-doubles.php';
class Environment extends Assertions {
 protected function setUp():void {
  $app=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($app);$app->instance('config',new \Illuminate\Config\Repository(['queue'=>['default'=>'null']]));
  $events=new \Illuminate\Events\Dispatcher($app);$manager=new \Illuminate\Queue\QueueManager($app);$manager->addConnector('null',fn()=>new \Illuminate\Queue\Connectors\NullConnector);
  $app->instance('queue',$manager);$app->instance('events',$events);$events->setQueueResolver(fn()=>$app['queue']);
  \Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($app);
 }
 protected function tearDown():void {\Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication(null);\Illuminate\Container\Container::setInstance(null);}
}
class_alias(Environment::class,'Orchestra\Testbench\TestCase');class_alias(\Illuminate\Support\Facades\Event::class,'Event');class_alias(\Illuminate\Support\Facades\Queue::class,'Queue');require $argv[1].'/QueuedListenersTest.php';
$class=\Illuminate\Tests\Integration\Queue\QueuedListenersTest::class;$cases=[];
foreach(get_class_methods($class)as$method){
 if(!str_starts_with($method,'test'))continue;$assertions=[];$test=new$class;(new \ReflectionMethod($test,'setUp'))->invoke($test);
 try{$test->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];}finally{(new \ReflectionMethod($test,'tearDown'))->invoke($test);}
}
require $argv[1].'/QueuedEventsTest.php';
$unitClass=\Illuminate\Tests\Events\QueuedEventsTest::class;
$selected=['testQueuedEventHandlersAreQueued','testCustomizedQueuedEventHandlersAreQueued','testQueueIsSetByGetQueue','testQueueIsSetByGetQueueDynamically','testQueueIsSetUsingQueueRoutes','testConnectionIsSetUsingForwardedQueue','testQueuePropagateRetryUntilAndMaxExceptions','testQueuePropagatesCountCrashesAsExceptions','testQueuePropagateTries','testQueuePropagateMessageGroupProperty','testQueuePropagateMessageGroupMethodOverProperty','testDispatchesOnQueueDefinedWithEnum'];
$selected=array_merge($selected,['testQueuePropagatesShouldBeUnique','testUniqueListenerNotQueuedWhenLockNotAcquired','testQueuePropagatesShouldBeUniqueUntilProcessing','testQueuePropagatesUniqueIdFromMethod','testUniqueLockKeyUsesListenerClassName','testUniqueLockIsAcquiredWithListenerClassName','testUniqueViaUsesListenerCacheRepository','testUniqueLockIsReleasedOnProcessingWithListenerClassName','testUniqueUntilProcessingLockIsReleasedBeforeHandling']);
$selected=array_merge($selected,['testQueuePropagatesDebounceOptions','testExplicitListenerDelayTakesPrecedenceOverDebounceDelay','testDebouncedListenerMaxWaitForcesImmediateExecution','testDebounceViaUsesListenerCacheRepository','testDebouncedListenerCannotAlsoBeUnique']);
$selected=array_merge($selected,['testQueueIsSetByGetConnection','testDelayIsSetByWithDelay','testQueueIsSetByGetConnectionDynamically','testDelayIsSetByWithDelayDynamically']);
foreach($selected as$method){$assertions=[];$expectedClass=null;$expectedMessage=null;ListenerLockDoubles::$created=[];try{
 $caught=null;try{(new $unitClass)->$method();}catch(\Throwable $error){$caught=$error;}
 if($expectedClass){if(!$caught instanceof $expectedClass||($expectedMessage!==null&&!str_contains($caught->getMessage(),$expectedMessage)))throw new \RuntimeException('Original expected exception failed.',previous:$caught);$assertions[]=['exception',class_basename($caught),$caught->getMessage()];}elseif($caught)throw$caught;
 foreach(ListenerLockDoubles::$created as$double)$double->verify();$case=['source'=>$method,'assertions'=>$assertions];
 if($method==='testUniqueLockKeyUsesListenerClassName'){$case['nativeListenerName']=$assertions[0][1];$case['nativeLockKey']=$assertions[1][1];$case['assertions'][0][1]='<listener-type>';$case['assertions'][1][1]='<listener-lock-key>';}
 if($method==='testDebounceViaUsesListenerCacheRepository')$case['assertions'][1][1]='<debounce-owner>';
 $cases[]=$case;
}finally{\Illuminate\Container\Container::setInstance(null);\Illuminate\Support\Carbon::setTestNow();}}
$remaining=array_values(array_filter(get_class_methods($unitClass),fn($method)=>str_starts_with($method,'test')&&!in_array($method,$selected,true)));
file_put_contents($argv[2],json_encode(['reference'=>'Original optional integration and selected option/uniqueness/debounce unit methods unchanged; production dispatcher/listener/unique/debounce locks/queue fake/queued handler; strict cache/lock/connection/submission expectations including call order and predicates; original assertions precede CLR-name/owner normalization and native lock names remain recorded','remainingMethods'=>$remaining,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
