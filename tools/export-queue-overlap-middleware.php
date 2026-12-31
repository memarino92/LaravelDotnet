<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-overlap-middleware']['installedFiles']as$file=>$hash)
 if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Overlap source differs from pin: '.$file);
\Illuminate\Support\Carbon::setTestNow('2026-01-31T12:00:00.500000+00:00');
$depth=0;
function value($value){
 if($value instanceof \UnitEnum)return ['type'=>'enum','class'=>(new \ReflectionClass($value))->getShortName(),'name'=>$value->name];
 if($value instanceof \DateTimeInterface)return ['type'=>'date','value'=>$value->format('Y-m-d\TH:i:s.uP')];
 if($value instanceof \DateInterval)return ['type'=>'interval','years'=>$value->y,'months'=>$value->m,'days'=>$value->d,'hours'=>$value->h,'minutes'=>$value->i,'seconds'=>$value->s,'microseconds'=>(int)round($value->f*1000000),'invert'=>(bool)$value->invert];
 return $value;
}
function settings($middleware){return ['key'=>$middleware->key,'releaseAfter'=>value($middleware->releaseAfter),'expiresAfter'=>$middleware->expiresAfter,'prefix'=>$middleware->prefix,'shareKey'=>$middleware->shareKey];}
class RecordedArrayLock extends \Illuminate\Cache\ArrayLock {
 public function acquire(){$result=parent::acquire();if($GLOBALS['depth']===0)$GLOBALS['events'][]=['op'=>'cache-acquire','key'=>$this->name,'seconds'=>$this->seconds,'result'=>$result];return $result;}
}
class RecordedArrayStore extends \Illuminate\Cache\ArrayStore {public function lock($name,$seconds=0,$owner=null){return new RecordedArrayLock($this,$name,$seconds,$owner);}}
class QueueTestCase {
 public $app;public $expectedException=null;
 public function __construct(){$this->app=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($this->app);$this->app->instance(\Illuminate\Contracts\Cache\Repository::class,new \Illuminate\Cache\Repository(new RecordedArrayStore));}
 public function assertTrue($value){if($value!==true)throw new \RuntimeException('Original overlap assertion failed.');}
 public function assertFalse($value){$this->assertTrue($value===false);}public function assertSame($expected,$actual){$this->assertTrue($expected===$actual);}
 public function expectException($class){$this->expectedException=$class;}
}
class_alias(QueueTestCase::class,'Illuminate\Tests\Integration\Queue\QueueTestCase');
class ObservedOverlap extends \Illuminate\Queue\Middleware\WithoutOverlapping {
 private $inputKey;
 public function __construct(...$arguments){$this->inputKey=$arguments[0]??'';parent::__construct(...$arguments);}
 public function getLockKey($job){$result=parent::getLockKey($job);if($GLOBALS['depth']===0)$GLOBALS['events'][]=['op'=>'key','class'=>(new \ReflectionClass($job))->getShortName(),'settings'=>settings($this),'inputKey'=>value($this->inputKey),'result'=>$result];return $result;}
}
class ObservedHandler extends \Illuminate\Queue\CallQueuedHandler {
 public function call($job,$data){$GLOBALS['depth']++;$error=null;try{$result=parent::call($job,$data);}catch(\Throwable $failure){$error=$failure;}finally{$GLOBALS['depth']--;}
  $command=unserialize($data['command']);$class=get_class($command);
  $GLOBALS['events'][]=['op'=>'handle','class'=>(new \ReflectionClass($command))->getShortName(),'state'=>['deleted'=>$job->isDeleted(),'released'=>$job->isReleased(),'failed'=>$job->hasFailed(),'delay'=>$job->releaseDelay],'handled'=>$class::$handled,'error'=>$error?(new \ReflectionClass($error))->getShortName():null];
  if($error)throw$error;return$result??null;
 }
}
$source=str_replace(['use Illuminate\Queue\Middleware\WithoutOverlapping;','use Illuminate\Queue\CallQueuedHandler;'],['use LaravelDotnetReference\ObservedOverlap as WithoutOverlapping;','use LaravelDotnetReference\ObservedHandler as CallQueuedHandler;'],file_get_contents($argv[1].'/WithoutOverlappingJobsTest.php'));
file_put_contents($argv[1].'/ReplayWithoutOverlappingJobsTest.php',$source);require $argv[1].'/ReplayWithoutOverlappingJobsTest.php';
$originalMethods=[];$cases=[];$class=\Illuminate\Tests\Integration\Queue\WithoutOverlappingJobsTest::class;
foreach(get_class_methods($class)as$method)if(str_starts_with($method,'test')){
 $events=[];$depth=0;$test=new$class;$error=null;try{$test->$method();}catch(\Throwable $failure){$error=$failure;}
 if($test->expectedException===null&&$error)throw$error;
 if($test->expectedException!==null&&!($error instanceof $test->expectedException))throw new \RuntimeException('Original expected exception not observed.');
 $originalMethods[]=$method;$cases[]=['source'=>$method,'events'=>$events];
}
$inverted=new \DateInterval('PT10S');$inverted->invert=1;$fractionLow=new \DateInterval('PT0S');$fractionLow->f=0.2;$fractionHigh=new \DateInterval('PT0S');$fractionHigh->f=0.8;
foreach([null,0,1,-1,1.5,'10seconds',new \DateTimeImmutable('2026-01-31T12:00:10+00:00'),new \DateTimeImmutable('2026-01-31T11:59:59+00:00'),new \DateInterval('PT10S'),new \DateInterval('P1M'),$inverted,$fractionLow,$fractionHigh]as$expiry){
 $middleware=new \Illuminate\Queue\Middleware\WithoutOverlapping('expiry',0,$expiry);
 $cases[]=['source'=>'expiry-values','expiry'=>value($expiry),'seconds'=>$middleware->expiresAfter];
}
\Illuminate\Container\Container::setInstance(null);\Illuminate\Support\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['originalMethods'=>$originalMethods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
