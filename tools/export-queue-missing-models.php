<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-missing-models']['installedFiles'] as $file=>$hash)
 if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Missing model source differs from pin: '.$file);
class StaticAssertions {
 public static function assertTrue($value){if($value!==true)throw new \RuntimeException('Original assertion failed.');}
 public static function assertFalse($value){self::assertTrue($value===false);}
 public static function assertInstanceOf($class,$value){self::assertTrue($value instanceof $class);}
 public static function assertCount($count,$value,$message=''){self::assertTrue(count($value)===$count);}
}
class Assertions extends StaticAssertions {
 public $app;
 public function __construct(){
  $this->app=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($this->app);
  $this->app->instance('events',new \Illuminate\Events\Dispatcher($this->app));$this->app->instance('cache',new \Illuminate\Cache\CacheManager($this->app));
  \Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($this->app);
 }
}
class_alias(Assertions::class,'Orchestra\Testbench\TestCase');class_alias(StaticAssertions::class,'PHPUnit\Framework\Assert');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
function snapshot($job){return ['deleted'=>$job->isDeleted(),'released'=>$job->isReleased(),'failed'=>$job->hasFailed(),'error'=>$job->failedWith?(new \ReflectionClass($job->failedWith))->getShortName():null];}
class ObservedHandler extends \Illuminate\Queue\CallQueuedHandler {
 public function call($job,$data){$result=parent::call($job,$data);$GLOBALS['events'][]=['op'=>'restoration','state'=>snapshot($job)];return $result;}
}
class Expectation {
 public $value=null;public bool $forbidden=false;public int $calls=0;
 public function returns($value){$this->value=$value;return $this;}public function never(){$this->forbidden=true;return $this;}
}
class RecordingJob extends \Illuminate\Queue\Jobs\FakeJob {
 public $expectations=[];
 public function expects($method){return $this->expectations[$method]=new Expectation;}
 private function record($method){$e=$this->expectations[$method]??throw new \RuntimeException('Unexpected job call '.$method);if($e->forbidden)throw new \RuntimeException('Forbidden job call '.$method);$e->calls++;return $e->value;}
 public function payload(){return $this->record('payload');}public function resolveQueuedJobClass(){return $this->record('resolveQueuedJobClass');}
 public function delete(){$this->record('delete');parent::delete();}public function fail($error=null){$this->record('fail');parent::fail($error);}
 public function markAsFailed(){$this->record('markAsFailed');parent::markAsFailed();}
}
class Double {public static function for($class){if($class!==\Illuminate\Contracts\Queue\Job::class)throw new \RuntimeException('Unexpected mock');$job=new RecordingJob;$GLOBALS['doubles'][]=$job;return $job;}}
class_alias(Double::class,'JMac\Testing\Double');
$source=str_replace('use Illuminate\Queue\CallQueuedHandler;','use LaravelDotnetReference\ObservedHandler as CallQueuedHandler;',file_get_contents($argv[1].'/CallQueuedHandlerTest.php'));
file_put_contents($argv[1].'/ReplayCallQueuedHandlerTest.php',$source);require $argv[1].'/ReplayCallQueuedHandlerTest.php';
$originalMethods=['testJobIsMarkedAsFailedIfModelNotFoundExceptionIsThrown','testJobIsDeletedIfHasDeleteProperty','testJobIsDeletedIfHasDeleteAttribute'];$cases=[];
foreach($originalMethods as $method){$events=[];$doubles=[];(new \Illuminate\Tests\Integration\Queue\CallQueuedHandlerTest)->$method();foreach($doubles as $double)foreach($double->expectations as $name=>$e)if(!$e->forbidden&&$e->calls!==1)throw new \RuntimeException('Original expectation count differs: '.$name);$cases[]=['source'=>$method,'events'=>$events];}
class MissingCommand {public function __wakeup(){throw new \Illuminate\Database\Eloquent\ModelNotFoundException('missing');}}
class PolicyJob extends \Illuminate\Queue\Jobs\FakeJob {public function __construct(private $policy){}public function payload(){return ['deleteWhenMissingModels'=>$this->policy];}public function resolveQueuedJobClass(){return MissingCommand::class;}}
foreach([null,false,true,0,1,'','0','1',[],['enabled']] as $policy){
 $events=[];$container=new \Illuminate\Container\Container;$handler=new ObservedHandler(new \Illuminate\Bus\Dispatcher($container),$container);$handler->call(new PolicyJob($policy),['command'=>serialize(new MissingCommand)]);$cases[]=['source'=>'restoration-policy-values','policy'=>$policy,'events'=>$events];
}
#[\Illuminate\Queue\Attributes\DeleteWhenMissingModels]class AttributePolicy {}
class InheritedPolicy extends AttributePolicy {}
class ChildPropertyPolicy extends AttributePolicy {public $deleteWhenMissingModels=false;}
#[\Illuminate\Queue\Attributes\DeleteWhenMissingModels]class OwnPropertyPolicy {public $deleteWhenMissingModels=false;}
class PropertyPolicy {public $deleteWhenMissingModels=true;}
class NoPolicy {}
class PolicyQueue extends \Illuminate\Queue\NullQueue {public function policy($job){return $this->getAttributeValue($job,\Illuminate\Queue\Attributes\DeleteWhenMissingModels::class,'deleteWhenMissingModels')??false;}}
foreach([new AttributePolicy,new InheritedPolicy,new ChildPropertyPolicy,new OwnPropertyPolicy,new PropertyPolicy,new NoPolicy] as $job){$cases[]=['source'=>'payload-policy-values','class'=>(new \ReflectionClass($job))->getShortName(),'policy'=>(new PolicyQueue)->policy($job)];}
\Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication(null);\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>$originalMethods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
