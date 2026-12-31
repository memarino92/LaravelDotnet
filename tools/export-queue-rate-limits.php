<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-rate-limits']['installedFiles']as$file=>$hash)
 if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Queue limiter source differs from pin: '.$file);
function value($value){if($value instanceof \UnitEnum)return ['type'=>'enum','class'=>(new \ReflectionClass($value))->getShortName(),'name'=>$value->name];if($value instanceof \DateTimeInterface)return ['type'=>'date','value'=>$value->format('Y-m-d\TH:i:s.uP')];return$value;}
function jobClass($job){$reflection=new \ReflectionClass($job);return $reflection->isAnonymous()?'anonymous':$reflection->getShortName();}
function jobState($job){$anonymous=jobClass($job)==='anonymous';if(!$anonymous)$job=$job->job??$job;return ['deleted'=>$anonymous?null:$job->isDeleted(),'released'=>$anonymous?$job->released:$job->isReleased(),'failed'=>$anonymous?null:$job->hasFailed(),'delay'=>$anonymous?null:$job->releaseDelay];}
class ReferenceClock {public static function setTestNow($value){\Illuminate\Support\Carbon::setTestNow($value);$GLOBALS['events'][]=['op'=>'clock','now'=>\Illuminate\Support\Carbon::now()->format('Y-m-d\TH:i:s.uP')];}}
class RecordedContainer extends \Illuminate\Container\Container {
 public function instance($abstract,$instance){$result=parent::instance($abstract,$instance);if($abstract===ObservedLimiter::class)parent::instance(\Illuminate\Cache\RateLimiter::class,$instance);return$result;}
}
class Assertions {
 public $app;
 public function __construct(){$this->app=new RecordedContainer;\Illuminate\Container\Container::setInstance($this->app);$this->app->instance(ObservedLimiter::class,new ObservedLimiter(new \Illuminate\Cache\Repository(new \Illuminate\Cache\ArrayStore)));}
 public function assertTrue($value){if($value!==true)throw new \RuntimeException('Original queue limit assertion failed.');}public function assertFalse($value){$this->assertTrue($value===false);}
 public function assertSame($expected,$actual){$this->assertTrue($expected===$actual);}public function assertNull($value){$this->assertSame(null,$value);}
 public function assertGreaterThanOrEqual($expected,$actual){$this->assertTrue($actual>=$expected);}public function assertInstanceOf($class,$value){$this->assertTrue($value instanceof $class);}
}
class_alias(Assertions::class,'Orchestra\Testbench\TestCase');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
class Expectation {
 public int $count=1,$calls=0;public $values=[];
 public function times($count){$this->count=$count;return$this;}public function returns(...$values){$this->values=$values;return$this;}
 public function invoke(){if(++$this->calls>$this->count)throw new \RuntimeException('Original cache expectation exceeded.');return count($this->values)===1?$this->values[0]:$this->values[$this->calls-1];}
}
class RecordingRepository extends \Illuminate\Cache\Repository {
 public $expectations=[];
 public function expects($method){return$this->expectations[$method]=new Expectation;}
 private function record($method){return($this->expectations[$method]??throw new \RuntimeException('Unexpected cache call '.$method))->invoke();}
 public function get($key,$default=null):mixed{return$this->record('get');}public function has($key):bool{return$this->record('has');}
 public function add($key,$value,$ttl=null){return$this->record('add');}public function increment($key,$value=1){return$this->record('increment');}public function getStore(){return$this->record('getStore');}
}
class Double {public static function for($class){if($class!==\Illuminate\Contracts\Cache\Repository::class)throw new \RuntimeException('Unexpected stub class.');$cache=new RecordingRepository(new \Illuminate\Cache\ArrayStore);$GLOBALS['doubles'][]=$cache;return$cache;}}
class_alias(Double::class,'JMac\Testing\Double');
class ObservedLimiter extends \Illuminate\Cache\RateLimiter {
 public function __construct($cache){parent::__construct($cache);$GLOBALS['events'][]=['op'=>'new-limiter','mock'=>$cache instanceof RecordingRepository];}
 public function for($name,\Closure $callback){$GLOBALS['events'][]=['op'=>'register','name'=>value($name)];return parent::for($name,$callback);}
 public function attempts($key){$result=parent::attempts($key);if(!($GLOBALS['inStage']??false))$GLOBALS['events'][]=['op'=>'attempts','key'=>$key,'result'=>$result];return$result;}
}
class ObservedRateLimited extends \Illuminate\Queue\Middleware\RateLimited {
 private function settings(){return ['name'=>$this->limiterName,'releaseAfter'=>value($this->releaseAfter),'shouldRelease'=>$this->shouldRelease];}
 public function handle($job,$next){$GLOBALS['inStage']=true;try{$result=parent::handle($job,$next);}finally{$GLOBALS['inStage']=false;}
  $class=get_class($job);$GLOBALS['events'][]=['op'=>'stage','class'=>jobClass($job),'viaHandler'=>$GLOBALS['inHandler']??false,'settings'=>$this->settings(),'state'=>jobState($job),'handled'=>property_exists($class,'handled')?$class::$handled:null,'result'=>$result===$job?'self':$result];return$result;
 }
 public function __sleep(){$fields=parent::__sleep();$GLOBALS['events'][]=['op'=>'serialize','settings'=>$this->settings()];return$fields;}
 public function __wakeup(){parent::__wakeup();$GLOBALS['events'][]=['op'=>'restore','settings'=>$this->settings(),'bound'=>$this->limiter instanceof \Illuminate\Cache\RateLimiter];}
}
class ObservedHandler extends \Illuminate\Queue\CallQueuedHandler {
 public function call($job,$data){$GLOBALS['inHandler']=true;try{$result=parent::call($job,$data);}finally{$GLOBALS['inHandler']=false;}
  preg_match('/^O:\d+:"([^"]+)":/',$data['command'],$matches);$class=$matches[1];$GLOBALS['events'][]=['op'=>'job','class'=>(new \ReflectionClass($class))->getShortName(),'state'=>jobState($job),'handled'=>$class::$handled];return$result;
 }
}
$source=str_replace(['use Illuminate\Cache\RateLimiter;','use Illuminate\Container\Container;','use Illuminate\Queue\Middleware\RateLimited;','use Illuminate\Queue\CallQueuedHandler;','Carbon::setTestNow('],['use LaravelDotnetReference\ObservedLimiter as RateLimiter;','use LaravelDotnetReference\RecordedContainer as Container;','use LaravelDotnetReference\ObservedRateLimited as RateLimited;','use LaravelDotnetReference\ObservedHandler as CallQueuedHandler;','\LaravelDotnetReference\ReferenceClock::setTestNow('],file_get_contents($argv[1].'/RateLimitedTest.php'));
file_put_contents($argv[1].'/ReplayRateLimitedTest.php',$source);require $argv[1].'/ReplayRateLimitedTest.php';
$originalMethods=[];$cases=[];$class=\Illuminate\Tests\Integration\Queue\RateLimitedTest::class;
foreach(get_class_methods($class)as$method)if(str_starts_with($method,'test')){
 \Illuminate\Support\Carbon::setTestNow('2026-01-31T12:00:00.000000+00:00');$events=[];$doubles=[];$inStage=false;$inHandler=false;(new$class)->$method();
 foreach($doubles as$double)foreach($double->expectations as$name=>$expectation)if($expectation->calls!==$expectation->count)throw new \RuntimeException('Original cache expectation not reached: '.$name);
 $originalMethods[]=$method;$cases[]=['source'=>$method,'events'=>$events];
}
\Illuminate\Support\Carbon::setTestNow();\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>$originalMethods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
