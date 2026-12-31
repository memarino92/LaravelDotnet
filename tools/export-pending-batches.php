<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['pending-batches']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
function value($value){return match(true){$value instanceof \Illuminate\Bus\PendingBatch=>'pending-batch',$value instanceof \Illuminate\Bus\Batch=>'batch',default=>$value};}
class StaticAssertions {
 public static function assertSame($expected,$actual,$message=''){if($expected!==$actual)throw new \RuntimeException($message?:'Original same assertion failed.');$GLOBALS['assertions'][]=['same',value($actual)];}
 public static function assertTrue($actual,$message=''){self::assertSame(true,$actual,$message);}public static function assertFalse($actual,$message=''){self::assertSame(false,$actual,$message);}public static function assertNull($actual,$message=''){self::assertSame(null,$actual,$message);}
 public static function assertCount($expected,$actual,$message=''){self::assertSame($expected,count($actual),$message);}
 public static function assertEmpty($actual,$message=''){if(!empty($actual))throw new \RuntimeException($message?:'Original empty assertion failed.');$GLOBALS['assertions'][]=['empty',true];}
 public static function assertArrayHasKey($key,$actual,$message=''){self::assertTrue(array_key_exists($key,$actual),$message);}
 public static function assertInstanceOf($class,$actual,$message=''){if(!$actual instanceof$class)throw new \RuntimeException($message?:'Original instance assertion failed.');$GLOBALS['assertions'][]=['instance',value($actual)];}
}
class Assertions extends StaticAssertions {
 public ?string $expectedException=null;public function expectException($class){$this->expectedException=$class;}public function expectNotToPerformAssertions(){}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');class_alias(StaticAssertions::class,'PHPUnit\Framework\Assert');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
class Argument {public function __construct(public string $class){}public static function type($class){return new self($class);}}
class_alias(Argument::class,'JMac\Testing\Matching\Argument');
class Expectation {
 public ?array $arguments=null;public $result=null,$resolver=null;public int $calls=0;
 public function with(...$values){$this->arguments=$values;return$this;}public function returns($value){$this->result=$value;return$this;}public function resolves($callback){$this->resolver=$callback;return$this;}
 public function invoke($method,$args){if(++$this->calls!==1)throw new \RuntimeException('Repeated original expectation: '.$method);
 if($this->arguments!==null){if(count($args)!==count($this->arguments))throw new \RuntimeException('Original argument count differs.');foreach($args as$index=>$actual){$expected=$this->arguments[$index];if($expected instanceof Argument ? !$actual instanceof $expected->class : $actual!==$expected)throw new \RuntimeException('Original argument differs.');}}
 $GLOBALS['effects'][]=$method;return$this->resolver?($this->resolver)(...$args):$this->result;
 }
}
trait RecordsExpectations {
 public array $expectations=[];public function expects($method){return$this->expectations[$method]=new Expectation;}
 public function invoke($method,$args){return($this->expectations[$method]??throw new \RuntimeException('Unexpected native call: '.$method))->invoke($method,$args);}
 public function verify(){foreach($this->expectations as$method=>$expectation)if($expectation->calls!==1)throw new \RuntimeException('Unmet native expectation: '.$method);}
}
class RecordingBatch extends \Illuminate\Bus\Batch {
 use RecordsExpectations;public function __construct(){$this->id='batch';}public function add($jobs){return$this->invoke('add',[$jobs]);}
}
class RecordingRepository implements \Illuminate\Bus\BatchRepository {
 use RecordsExpectations;
 public function get($limit,$before){throw new \RuntimeException('Unexpected get.');}public function find(string $batchId){throw new \RuntimeException('Unexpected find.');}
 public function store(\Illuminate\Bus\PendingBatch $batch){return$this->invoke('store',[$batch]);}public function delete(string $batchId){return$this->invoke('delete',[$batchId]);}
 public function incrementTotalJobs(string $batchId,int $amount){throw new \RuntimeException('Unexpected count.');}public function decrementPendingJobs(string $batchId,string $jobId){throw new \RuntimeException('Unexpected count.');}public function incrementFailedJobs(string $batchId,string $jobId){throw new \RuntimeException('Unexpected count.');}
 public function markAsFinished(string $batchId){throw new \RuntimeException('Unexpected finish.');}public function cancel(string $batchId){throw new \RuntimeException('Unexpected cancel.');}public function transaction(\Closure $callback){throw new \RuntimeException('Unexpected transaction.');}public function rollBack(){throw new \RuntimeException('Unexpected rollback.');}
}
class Double {public static function for($class){$double=match($class){\Illuminate\Bus\BatchRepository::class=>new RecordingRepository,\Illuminate\Bus\Batch::class=>new RecordingBatch,default=>throw new \RuntimeException('Unexpected double type.')};$GLOBALS['doubles'][]=$double;return$double;}}
class_alias(Double::class,'JMac\Testing\Double');require $argv[1].'/BusPendingBatchTest.php';
$cases=[];$methods=[];$class=\Illuminate\Tests\Bus\BusPendingBatchTest::class;
foreach(get_class_methods($class)as$method)if(str_starts_with($method,'test')){
 $test=new$class;$assertions=[];$effects=[];$doubles=[];$failure=null;
 try{$test->$method();}catch(\Throwable$error){if(!$test->expectedException||!$error instanceof $test->expectedException)throw$error;$failure=(new \ReflectionClass($error))->getShortName();}
 if($test->expectedException&&!$failure)throw new \RuntimeException('Expected original exception was not thrown.');foreach($doubles as$double)$double->verify();
 $methods[]=$method;$cases[]=['source'=>$method,'assertions'=>$assertions,'effects'=>$effects,'error'=>$failure];
}
$container=new \Illuminate\Container\Container;$container->instance(\Illuminate\Contracts\Events\Dispatcher::class,new \Illuminate\Events\Dispatcher);
$pending=new \Illuminate\Bus\PendingBatch($container,new \Illuminate\Support\Collection([new \Illuminate\Tests\Bus\BatchableJob]));
$repository=new RecordingRepository;$stored=new RecordingBatch;$repository->expects('store')->with($pending)->returns($stored);$stored->expects('add')->resolves(function(){throw new \RuntimeException('add failed');});$repository->expects('delete')->with('batch');$container->instance(\Illuminate\Bus\BatchRepository::class,$repository);$effects=[];$failure=null;
try{$pending->dispatch();}catch(\RuntimeException$error){$failure=$error->getMessage();}$repository->verify();$stored->verify();
$cases[]=['source'=>'cleanup-after-add-failure','effects'=>$effects,'error'=>$failure];
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
