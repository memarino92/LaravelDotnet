<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queued-listeners']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class Assertions {
 public static function assertTrue($value,$message=''){if($value!==true)throw new \RuntimeException('Original true assertion failed. '.$message);$GLOBALS['assertions'][]=['true',true];}
 public static function assertCount($count,$value,$message=''){if(count($value)!==$count)throw new \RuntimeException('Original count assertion failed. '.$message);$GLOBALS['assertions'][]=['count',count($value)];}
}
class_alias(Assertions::class,'PHPUnit\Framework\Assert');
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');
eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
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
foreach($selected as$method){$assertions=[];try{(new $unitClass)->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];}finally{\Illuminate\Container\Container::setInstance(null);}}
$remaining=array_values(array_filter(get_class_methods($unitClass),fn($method)=>str_starts_with($method,'test')&&!in_array($method,$selected,true)));
file_put_contents($argv[2],json_encode(['reference'=>'Original optional integration method and selected queue-option unit methods unchanged; container/facade setup adapter, production Dispatcher/CallQueuedListener/QueueFake, original assertions and filtering callbacks execute; no JMac calls in selected methods','remainingMethods'=>$remaining,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
