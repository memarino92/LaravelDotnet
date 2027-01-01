<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-manager']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class Assertions {
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original assertSame failed.');$GLOBALS['assertions'][]=['same',$actual instanceof \Illuminate\Container\Container?['container'=>true]:$actual];}
 public function assertInstanceOf($expected,$actual){if(!$actual instanceof $expected)throw new \RuntimeException('Original instance assertion failed.');$GLOBALS['assertions'][]=['instance',class_basename($actual)];}
 public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Original true assertion failed.');$GLOBALS['assertions'][]=['true',true];}
 public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Original false assertion failed.');$GLOBALS['assertions'][]=['false',false];}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');require $argv[1].'/QueueManagerTest.php';
$class=\Illuminate\Tests\Queue\QueueManagerTest::class;$cases=[];
foreach(get_class_methods($class)as$method){
 if(!str_starts_with($method,'test'))continue;$assertions=[];$test=new$class;$test->$method();
 $cases[]=['source'=>$method,'assertions'=>$assertions];(new \ReflectionMethod($class,'tearDown'))->invoke($test);
}
$hooks=[];$app=new \Illuminate\Container\Container;$dispatcher=new \Illuminate\Events\Dispatcher($app);$app['events']=$dispatcher;$manager=new \Illuminate\Queue\QueueManager($app);
foreach(['before'=>'JobProcessing','after'=>'JobProcessed','exceptionOccurred'=>'JobExceptionOccurred','looping'=>'Looping','failing'=>'JobFailed','starting'=>'WorkerStarting','stopping'=>'WorkerStopping']as$method=>$event){
 $token=new \stdClass;$seen=[];$manager->$method(function($value)use($token,$method,&$seen){if($value!==$token)throw new \RuntimeException('Lifecycle callback lost its event identity.');$seen[]=$method;return $method;});
 $responses=$dispatcher->dispatch('Illuminate\\Queue\\Events\\'.$event,[$token]);if($seen!==[$method]||$responses!==[$method])throw new \RuntimeException('Lifecycle hook did not preserve callback response.');
 $hooks[]=['method'=>$method,'event'=>$event,'responses'=>$responses,'calls'=>count($seen)];
}
$dispatcher->forget(\Illuminate\Queue\Events\Looping::class);$manager->looping(fn()=>false);if($dispatcher->until(\Illuminate\Queue\Events\Looping::class)!==false)throw new \RuntimeException('Looping veto lost.');
if((new \ReflectionProperty($manager,'connections'))->getValue($manager)!==[])throw new \RuntimeException('Lifecycle registration resolved a connection.');
file_put_contents($argv[2],json_encode(['reference'=>'All original QueueManagerTest methods; container identity normalized only after native assertion','remainingMethods'=>[],'cases'=>$cases,'lifecycleHooks'=>$hooks,'loopingVeto'=>false],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
