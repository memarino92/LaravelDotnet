<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-exception-throttling']['installedFiles']as$file=>$hash)
 if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Exception throttle source differs from pin: '.$file);
function jobClass($job){$r=new \ReflectionClass($job);return$r->isAnonymous()?'anonymous:'.$r->getStartLine():$r->getShortName();}
function jobState($job){
 $context=$job->job??null;
 if($context)return ['deleted'=>$context->isDeleted(),'released'=>$context->isReleased(),'failed'=>$context->hasFailed(),'delay'=>$context->releaseDelay,'failedWith'=>$context->failedWith?(new \ReflectionClass($context->failedWith))->getShortName():null];
 if($job instanceof \Illuminate\Queue\Jobs\FakeJob)return ['deleted'=>$job->isDeleted(),'released'=>$job->isReleased(),'failed'=>$job->hasFailed(),'delay'=>$job->releaseDelay,'failedWith'=>$job->failedWith?(new \ReflectionClass($job->failedWith))->getShortName():null];
 return ['deleted'=>null,'released'=>$job->released??null,'failed'=>null,'delay'=>$job->releasedAfter??null,'failedWith'=>null];
}
function handled($job){$class=get_class($job);if(property_exists($class,'handled'))return(new \ReflectionProperty($class,'handled'))->isStatic()?$class::$handled:$job->handled;return null;}
class ReferenceClock {public static function setTestNow($value){\Illuminate\Support\Carbon::setTestNow($value);$GLOBALS['events'][]=['op'=>'clock','now'=>\Illuminate\Support\Carbon::now()->format('Y-m-d\TH:i:s.uP')];}}
class Exceptions {
 public static $reports=[];
 public static function fake(){self::$reports=[];$GLOBALS['events'][]=['op'=>'fake-reports'];}
 public static function capture($error){self::$reports[]=$error;$GLOBALS['events'][]=['op'=>'report','class'=>(new \ReflectionClass($error))->getShortName()];}
 public static function assertReported($class){foreach(self::$reports as$error)if($error instanceof$class)return;throw new \RuntimeException('Original reported exception not found.');}
 public static function assertReportedCount($count){if(count(self::$reports)!==$count)throw new \RuntimeException('Original report count differs.');}
}
if(function_exists('report'))throw new \RuntimeException('Unexpected pre-existing reporting helper.');
eval('namespace { function report($error){\\LaravelDotnetReference\\Exceptions::capture($error);} }');
class Assertions {
 public $app;
 public function __construct(){$this->app=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($this->app);$limiter=new ObservedLimiter(new \Illuminate\Cache\Repository(new \Illuminate\Cache\ArrayStore));$this->app->instance(ObservedLimiter::class,$limiter);$this->app->instance(\Illuminate\Cache\RateLimiter::class,$limiter);}
 public function assertTrue($value){if($value!==true)throw new \RuntimeException('Original exception throttle assertion failed.');}public function assertFalse($value){$this->assertTrue($value===false);}
 public function assertSame($expected,$actual){$this->assertTrue($expected===$actual);}public function assertGreaterThanOrEqual($expected,$actual){$this->assertTrue($actual>=$expected);}public function assertLessThanOrEqual($expected,$actual){$this->assertTrue($actual<=$expected);}
}
class_alias(Assertions::class,'Orchestra\Testbench\TestCase');
class ObservedLimiter extends \Illuminate\Cache\RateLimiter {
 public function __construct($cache){parent::__construct($cache);$GLOBALS['events'][]=['op'=>'new-limiter'];}
 public function attempts($key){$result=parent::attempts($key);if(!($GLOBALS['inStage']??false))$GLOBALS['events'][]=['op'=>'attempts','descriptor'=>$GLOBALS['keyAliases'][$key]??['mode'=>'raw','value'=>$key],'result'=>$result];return$result;}
}
class ObservedThrottle extends \Illuminate\Queue\Middleware\ThrottlesExceptions {
 private $lastDescriptor;
 protected function getKey($job){$key=parent::getKey($job);
  $descriptor=['prefix'=>$this->prefix,'mode'=>$this->key?'explicit':($this->byJob?'uuid':(method_exists($job,'displayName')?'display':'class')),'value'=>$this->key?:($this->byJob?$job->job->uuid():(method_exists($job,'displayName')?$job->displayName():jobClass($job)))];
  $GLOBALS['keyAliases'][$key]=$descriptor;$this->lastDescriptor=$descriptor;return$key;
 }
 private function settings(){return ['maxAttempts'=>$this->maxAttempts,'decaySeconds'=>$this->decaySeconds,'key'=>$this->key,'prefix'=>$this->prefix,'byJob'=>$this->byJob,'backoff'=>$this->retryAfterMinutes instanceof \Closure?'callback':$this->retryAfterMinutes,'when'=>$this->whenCallback!==null,'report'=>$this->reportCallback!==null,'deleteRules'=>count($this->deleteWhenCallbacks),'failRules'=>count($this->failWhenCallbacks)];}
 public function backoff($value){if($value instanceof \Closure){$original=$value;$value=function($error)use($original){$GLOBALS['backoffError']=$error;return$original($error);};}return parent::backoff($value);}
 public function report(?callable $callback=null){parent::report($callback);$original=$this->reportCallback;$this->reportCallback=function(...$arguments)use($original){return$GLOBALS['reportDecision']=$original(...$arguments);};return$this;}
 public function handle($job,$next){$GLOBALS['inStage']=true;$GLOBALS['nextError']=null;$GLOBALS['backoffError']=null;$GLOBALS['reportDecision']=null;$error=null;
  $wrapped=function($job)use($next){try{return$next($job);}catch(\Throwable $error){$GLOBALS['nextError']=$error;throw$error;}};
  try{$result=parent::handle($job,$wrapped);}catch(\Throwable $failure){$error=$failure;}finally{$GLOBALS['inStage']=false;}
  $GLOBALS['events'][]=['op'=>'stage','class'=>jobClass($job),'viaHandler'=>$GLOBALS['inHandler']??false,'settings'=>$this->settings(),'descriptor'=>$this->lastDescriptor,'state'=>jobState($job),'handled'=>handled($job),'result'=>isset($result)&&$result===$job?'self':($result??null),'error'=>$error?(new \ReflectionClass($error))->getShortName():null,'reportDecision'=>$GLOBALS['reportDecision'],'backoffSame'=>$GLOBALS['backoffError']!==null?$GLOBALS['backoffError']===$GLOBALS['nextError']:null];
  if($error)throw$error;return$result??null;
 }
}
class ObservedHandler extends \Illuminate\Queue\CallQueuedHandler {
 public function call($job,$data){$GLOBALS['inHandler']=true;try{$result=parent::call($job,$data);}finally{$GLOBALS['inHandler']=false;}
  preg_match('/^O:\d+:"([^"]+)":/',$data['command'],$matches);$class=$matches[1];$GLOBALS['events'][]=['op'=>'job','class'=>(new \ReflectionClass($class))->getShortName(),'state'=>jobState($job),'handled'=>$class::$handled];return$result;
 }
}
$source=str_replace(['use Illuminate\Cache\RateLimiter;','use Illuminate\Queue\Middleware\ThrottlesExceptions;','use Illuminate\Queue\CallQueuedHandler;','use Illuminate\Support\Facades\Exceptions;','Carbon::setTestNow('],['use LaravelDotnetReference\ObservedLimiter as RateLimiter;','use LaravelDotnetReference\ObservedThrottle as ThrottlesExceptions;','use LaravelDotnetReference\ObservedHandler as CallQueuedHandler;','use LaravelDotnetReference\Exceptions as Exceptions;','\LaravelDotnetReference\ReferenceClock::setTestNow('],file_get_contents($argv[1].'/ThrottlesExceptionsTest.php'));
file_put_contents($argv[1].'/ReplayThrottlesExceptionsTest.php',$source);require $argv[1].'/ReplayThrottlesExceptionsTest.php';
$originalMethods=[];$cases=[];$class=\Illuminate\Tests\Integration\Queue\ThrottlesExceptionsTest::class;
foreach(get_class_methods($class)as$method)if(str_starts_with($method,'test')){
 \Illuminate\Support\Carbon::setTestNow('2026-01-31T12:00:00+00:00');$events=[];$keyAliases=[];$inStage=false;$inHandler=false;Exceptions::$reports=[];(new$class)->$method();
 $originalMethods[]=$method;$cases[]=['source'=>$method,'events'=>$events];
}
$portable='LaravelDotnet.Tests.Queue.QueueExceptionThrottlingTests+DirectCommand';
$cases[]=['source'=>'portable-class-key','result'=>'laravel_throttles_exceptions:'.hash('xxh128',$portable)];
foreach([null,'','0','explicit']as$key)foreach([false,true]as$byJob){
 $subject=(new \Illuminate\Queue\Middleware\ThrottlesExceptions)->by($key)->withPrefix('custom:');if($byJob)$subject->byJob();
 $job=new class {public $job;public function displayName(){return 'portable-display';}};
 $job->job=new class extends \Illuminate\Queue\Jobs\FakeJob {public function uuid(){return 'job-id';}};
 $fetch=(function($value){return $this->getKey($value);})->bindTo($subject,\Illuminate\Queue\Middleware\ThrottlesExceptions::class);
 $cases[]=['source'=>'key-option-values','key'=>$key,'byJob'=>$byJob,'result'=>$fetch($job)];
}
\Illuminate\Support\Carbon::setTestNow();\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>$originalMethods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
