<?php
namespace LaravelDotnetReference;
require $argv[3];require $argv[1].'/Dispatchable.php';
if(PHP_VERSION!=='8.4.29'||!in_array('sqlite',\PDO::getAvailableDrivers(),true))throw new \RuntimeException('Pinned PHP with PDO SQLite required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['batch-lifecycle']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
function value($value){
 if($value instanceof \Illuminate\Bus\Batch)return'Batch';if($value instanceof \DateTimeInterface)return'CarbonImmutable';
 if(is_string($value)&&preg_match('/^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i',$value))return'<batch-id>';
 if(is_string($value)&&in_array($value,[\Illuminate\Bus\Batch::class,\Carbon\CarbonImmutable::class,\RuntimeException::class],true))return(new \ReflectionClass($value))->getShortName();return$value;
}
class StaticAssertions {
 public static function assertSame($expected,$actual,$message=''){if($expected!==$actual)throw new \RuntimeException($message?:'Original same assertion failed.');$GLOBALS['assertions'][]=['same',value($actual)];}
 public static function assertEquals($expected,$actual,$message=''){if($expected!=$actual)throw new \RuntimeException($message?:'Original equality assertion failed.');$GLOBALS['assertions'][]=['equals',value($actual)];}
 public static function assertTrue($actual,$message=''){self::assertSame(true,$actual,$message);}public static function assertFalse($actual,$message=''){self::assertSame(false,$actual,$message);}public static function assertNull($actual,$message=''){self::assertSame(null,$actual,$message);}
 public static function assertCount($expected,$actual,$message=''){self::assertSame($expected,count($actual),$message);}
 public static function assertIsString($actual){if(!is_string($actual))throw new \RuntimeException('Original string assertion failed.');$GLOBALS['assertions'][]=['string',true];}
 public static function assertInstanceOf($class,$actual){if(!$actual instanceof$class)throw new \RuntimeException('Original instance assertion failed.');$GLOBALS['assertions'][]=['instance',(new \ReflectionClass($class))->getShortName()];}
}
class Assertions extends StaticAssertions {
 public $database;
 public function __construct(){
  $this->database=new \Illuminate\Database\Capsule\Manager;$this->database->addConnection(['driver'=>'sqlite','database'=>':memory:']);$this->database->bootEloquent();$this->database->setAsGlobal();
  $this->database->getConnection()->statement('CREATE TABLE job_batches (id TEXT PRIMARY KEY,name TEXT,total_jobs INTEGER,pending_jobs INTEGER,failed_jobs INTEGER,failed_job_ids TEXT,options TEXT,created_at INTEGER,cancelled_at INTEGER,finished_at INTEGER)');
  $container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);\Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($container);
  foreach(array_keys($_SERVER)as$key)if(preg_match('/^__(finally|progress|then|catch|failure)/',$key))unset($_SERVER[$key]);foreach(['finally','progress','then','catch']as$key)$_SERVER['__'.$key.'.count']=0;
 }
 protected function setUp():void{}protected function tearDown():void{}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');class_alias(StaticAssertions::class,'PHPUnit\Framework\Assert');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
class Argument {public function __construct(public $predicate){}public static function satisfies($predicate){return new self($predicate);}}
class_alias(Argument::class,'JMac\Testing\Matching\Argument');
class Expectation {
 public ?array $arguments=null;public $result=null;public int $calls=0;public function with(...$args){$this->arguments=$args;return$this;}public function returns($value){$this->result=$value;return$this;}
 public function invoke($args){if(++$this->calls!==1)throw new \RuntimeException('Repeated original expectation.');if($this->arguments!==null){if(count($args)!==count($this->arguments))throw new \RuntimeException('Native argument count differs.');foreach($args as$index=>$actual){$expected=$this->arguments[$index];if($expected instanceof Argument ? !($expected->predicate)($actual) : $expected!==$actual)throw new \RuntimeException('Native argument mismatch.');}}return$this->result;}
}
function job($job){$short=(new \ReflectionClass($job))->getShortName();$kind=$job instanceof \Illuminate\Queue\CallQueuedClosure?'closure':(in_array($short,['ChainHeadJob','SecondTestJob','ThirdTestJob'],true)?$short:'job');return['kind'=>$kind,'batch'=>is_string($job->batchId??null),'queue'=>$job->queue??null,'connection'=>$job->connection??null,'chainQueue'=>$job->chainQueue??null,'chainConnection'=>$job->chainConnection??null,'chained'=>array_map(fn($item)=>job(unserialize($item)),$job->chained??[])];}
class ObservedQueue extends \Illuminate\Support\Testing\Fakes\QueueFake {
 public function bulk($jobs,$data='',$queue=null){$GLOBALS['bulk'][]=['queue'=>$queue,'data'=>$data,'jobs'=>array_map(__NAMESPACE__.'\\job',$jobs)];return parent::bulk($jobs,$data,$queue);}
}
class RecordingQueue extends ObservedQueue {
 public array $expectations=[];public function expects($method){return$this->expectations[$method]=new Expectation;}
 public function connection($value=null){return isset($this->expectations['connection'])?$this->expectations['connection']->invoke([$value]):parent::connection($value);}
 public function bulk($jobs,$data='',$queue=null){$this->expectations['bulk']->invoke([$jobs,$data,$queue]);return parent::bulk($jobs,$data,$queue);}
 public function verify(){foreach($this->expectations as$method=>$expected)if($expected->calls!==1)throw new \RuntimeException('Unmet native expectation: '.$method);}
}
class Double {public static function for($class){if(!in_array($class,[\Illuminate\Contracts\Queue\Factory::class,\Illuminate\Contracts\Queue\Queue::class],true))throw new \RuntimeException('Unexpected double.');$queue=new RecordingQueue(\Illuminate\Container\Container::getInstance());$GLOBALS['doubles'][]=$queue;return$queue;}}
class_alias(Double::class,'JMac\Testing\Double');
$source=str_replace('use Illuminate\Support\Testing\Fakes\QueueFake;','use LaravelDotnetReference\ObservedQueue as QueueFake;',file_get_contents($argv[1].'/BusBatchTest.php'));file_put_contents($argv[1].'/ReplayBusBatchTest.php',$source);require $argv[1].'/ReplayBusBatchTest.php';
$excluded=['test_chained_closure_after_multiple_batches_is_properly_dispatched','test_options_serialization_on_postgres','test_options_unserialize_on_postgres'];$methods=[];$cases=[];
foreach(get_class_methods(\Illuminate\Tests\Bus\BusBatchTest::class)as$method)if(str_starts_with($method,'test_')&&!in_array($method,$excluded,true)){
 $assertions=[];$bulk=[];$doubles=[];$test=new \Illuminate\Tests\Bus\BusBatchTest;$test->$method();foreach($doubles as$double)$double->verify();$rows=[];
 foreach($test->database->getConnection()->table('job_batches')->get()as$row)$rows[]=['total'=>$row->total_jobs,'pending'=>$row->pending_jobs,'failed'=>$row->failed_jobs,'failedIds'=>json_decode($row->failed_job_ids,true),'finished'=>$row->finished_at!==null,'cancelled'=>$row->cancelled_at!==null];
 $methods[]=$method;$cases[]=['source'=>$method,'assertions'=>$assertions,'bulk'=>$bulk,'rows'=>$rows,'callbacks'=>array_combine(['progress','then','catch','finally'],array_map(fn($key)=>$_SERVER['__'.$key.'.count'],['progress','then','catch','finally']))];
}
\Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication(null);\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'remainingMethods'=>$excluded,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
