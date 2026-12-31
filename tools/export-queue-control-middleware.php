<?php
namespace LaravelDotnetReference;
require $argv[3];require $argv[1].'/Dispatchable.php';
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-control-middleware']['installedFiles'] as $file=>$hash)
 if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Control middleware source differs from pin: '.$file);
class StaticAssertions {
 public static function assertSame($expected,$actual,$message=''){if($expected!==$actual)throw new \RuntimeException($message?:'Original assertion failed.');}
 public static function assertEquals($expected,$actual,$message=''){if($expected!=$actual)throw new \RuntimeException($message?:'Original assertion failed.');}
 public static function assertTrue($value,$message=''){self::assertSame(true,$value,$message);}public static function assertFalse($value,$message=''){self::assertSame(false,$value,$message);}
 public static function assertInstanceOf($class,$value,$message=''){if(!$value instanceof $class)throw new \RuntimeException($message?:'Original instance assertion failed.');}
}
class Assertions extends StaticAssertions {
 public $app;public function __construct(){$this->app=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($this->app);}
 protected function setUp():void {}public function fail($message){throw new \RuntimeException($message);}
}
class_alias(Assertions::class,'Orchestra\Testbench\TestCase');class_alias(StaticAssertions::class,'PHPUnit\Framework\Assert');
function member($command,$name){$r=new \ReflectionClass($command);return $r->hasProperty($name)?$r->getProperty($name)->getValue($command):null;}
class ObservedHandler extends \Illuminate\Queue\CallQueuedHandler {
 public function call($job,$data){
  $command=unserialize($data['command']);$class=get_class($command);$condition=member($command,'skip')??member($command,'release');$closure=$condition instanceof \Laravel\SerializableClosure\SerializableClosure;
  if($closure)$condition=($condition->getClosure())();
  $error=null;try{$result=parent::call($job,$data);}catch(\Throwable $failure){$error=$failure;}
  $GLOBALS['events'][]=['condition'=>$condition,'closure'=>$closure,'unless'=>member($command,'useUnless')??false,'delay'=>member($command,'releaseAfter')??0,
   'state'=>['deleted'=>$job->isDeleted(),'released'=>$job->isReleased(),'failed'=>$job->hasFailed(),'releaseDelay'=>$job->releaseDelay,'failedWith'=>$job->failedWith?(new \ReflectionClass($job->failedWith))->getShortName():null],
   'handled'=>property_exists($class,'handled')?$class::$handled:null,'error'=>$error?(new \ReflectionClass($error))->getShortName():null];
  if($error)throw $error;return $result??null;
 }
}
foreach(['SkipMiddlewareTest','ReleaseMiddlewareTest','FailOnExceptionMiddlewareTest']as$name){$source=str_replace('use Illuminate\Queue\CallQueuedHandler;','use LaravelDotnetReference\ObservedHandler as CallQueuedHandler;',file_get_contents($argv[1].'/'.$name.'.php'));file_put_contents($argv[1].'/Replay'.$name.'.php',$source);require $argv[1].'/Replay'.$name.'.php';}
$originalMethods=[];$cases=[];
foreach([\Illuminate\Tests\Integration\Queue\SkipMiddlewareTest::class,\Illuminate\Tests\Integration\Queue\ReleaseMiddlewareTest::class]as$class)
foreach(get_class_methods($class)as$method)if(str_starts_with($method,'test')){$events=[];(new $class)->$method();$originalMethods[]=$class.'::'.$method;$cases[]=['source'=>$class.'::'.$method,'events'=>$events];}
$class=\Illuminate\Tests\Integration\Queue\FailOnExceptionMiddlewareTest::class;
$originalMethods[]=$class.'::test_middleware';
foreach($class::middlewareDataProvider()as$name=>$args){$events=[];$test=new $class;(new \ReflectionMethod($test,'setUp'))->invoke($test);$test->test_middleware(...$args);$cases[]=['source'=>'fail-type-values','thrown'=>(new \ReflectionClass($args[0]))->getShortName(),'events'=>$events];}
$originalMethods[]=$class.'::test_can_test_against_job_properties';
foreach([['abc',true],['tots',false]]as$args){$events=[];$test=new $class;(new \ReflectionMethod($test,'setUp'))->invoke($test);$test->test_can_test_against_job_properties(...$args);$cases[]=['source'=>'fail-property-values','value'=>$args[0],'events'=>$events];}
foreach(['skip','release'] as $kind)foreach([false,true]as$unless)foreach([false,true]as$condition){
 $original=$condition;$calls=0;$nextCalls=0;$callback=function()use(&$calls,&$condition){$calls++;return $condition;};
 $class=$kind==='skip'?\Illuminate\Queue\Middleware\Skip::class:\Illuminate\Queue\Middleware\Release::class;
 $middleware=$kind==='skip'?($unless?$class::unless($callback):$class::when($callback)):($unless?$class::unless($callback,7):$class::when($callback,7));$creationCalls=$calls;$condition=!$condition;
 $command=new \Illuminate\Tests\Integration\Queue\SkipTestJob(false);$command->setJob($job=new \Illuminate\Queue\Jobs\FakeJob);$results=[];
 for($i=0;$i<2;$i++)$results[]=$middleware->handle($command,function($value)use(&$nextCalls){$nextCalls++;return 42;});
 $cases[]=['source'=>'factory-evaluation','kind'=>$kind,'unless'=>$unless,'condition'=>$original,'observed'=>['creationCalls'=>$creationCalls,'totalCalls'=>$calls,'nextCalls'=>$nextCalls,'results'=>$results,'released'=>$job->isReleased(),'releaseDelay'=>$job->releaseDelay]];
}
\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>$originalMethods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
