<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-missing-model-batches']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class StaticAssertions {
 public static function assertTrue($value){if($value!==true)throw new \RuntimeException('Original assertion failed.');}
 public static function assertCount($count,$value,$message=''){self::assertTrue(count($value)===$count);}
}
class Assertions extends StaticAssertions {
 public $app;public ?string $expectedException=null;
 public function __construct(){$this->app=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($this->app);$this->app->instance('events',new \Illuminate\Events\Dispatcher($this->app));$this->app->instance('cache',new \Illuminate\Cache\CacheManager($this->app));\Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($this->app);}
 public function expectException($class){$this->expectedException=$class;}
}
class_alias(Assertions::class,'Orchestra\Testbench\TestCase');class_alias(StaticAssertions::class,'PHPUnit\Framework\Assert');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
class Expectation {
 public ?array $arguments=null;public $value=null;public int $expected=1,$calls=0;
 public function with(...$args){$this->arguments=$args;return$this;}public function returns($value){$this->value=$value;return$this;}public function never(){$this->expected=0;return$this;}public function times($count){$this->expected=$count;return$this;}
 public function invoke($args){if(++$this->calls>$this->expected)throw new \RuntimeException('Exceeded original mock expectation.');if($this->arguments!==null&&$args!==$this->arguments)throw new \RuntimeException('Original mock argument differs.');return$this->value;}
}
trait RecordsExpectations {
 public array $expectations=[];public function expects($method){return$this->expectations[$method]=new Expectation;}
 public function invoke($method,$args=[]){return($this->expectations[$method]??throw new \RuntimeException('Unexpected native call: '.$method))->invoke($args);}
 public function verify(){foreach($this->expectations as$method=>$expected)if($expected->calls!==$expected->expected)throw new \RuntimeException('Original call count differs: '.$method);}
}
class RecordingJob extends \Illuminate\Queue\Jobs\FakeJob {
 use RecordsExpectations;public function payload(){return$this->invoke('payload');}public function uuid(){return$this->invoke('uuid');}public function resolveQueuedJobClass(){return$this->invoke('resolveQueuedJobClass');}
 public function delete(){$this->invoke('delete');parent::delete();}public function fail($error=null){$this->invoke('fail',[$error]);parent::fail($error);}public function markAsFailed(){$this->invoke('markAsFailed');parent::markAsFailed();}
}
class RecordingBatch extends \Illuminate\Bus\Batch {
 use RecordsExpectations;public function __construct(){}
 public function recordSuccessfulJob(string $jobId){$this->invoke('recordSuccessfulJob',[$jobId]);$GLOBALS['batchCalls'][]=['success',$jobId,null];}
 public function recordFailedJob(string $jobId,$error){$this->invoke('recordFailedJob',[$jobId,$error]);$GLOBALS['batchCalls'][]=['failure',$jobId,$error?->getMessage()];}
}
class RecordingRepository implements \Illuminate\Bus\BatchRepository {
 use RecordsExpectations;
 public function find(string $batchId){$GLOBALS['finds'][]=$batchId;return$this->invoke('find',[$batchId]);}
 public function get($limit,$before){throw new \RuntimeException('Unexpected get.');}public function store(\Illuminate\Bus\PendingBatch $batch){throw new \RuntimeException('Unexpected store.');}
 public function incrementTotalJobs(string $batchId,int $amount){throw new \RuntimeException('Unexpected count.');}public function decrementPendingJobs(string $batchId,string $jobId){throw new \RuntimeException('Unexpected count.');}public function incrementFailedJobs(string $batchId,string $jobId){throw new \RuntimeException('Unexpected count.');}
 public function markAsFinished(string $batchId){throw new \RuntimeException('Unexpected finish.');}public function cancel(string $batchId){throw new \RuntimeException('Unexpected cancel.');}public function delete(string $batchId){throw new \RuntimeException('Unexpected delete.');}public function transaction(\Closure $callback){throw new \RuntimeException('Unexpected transaction.');}public function rollBack(){throw new \RuntimeException('Unexpected rollback.');}
}
class Double {public static function for($class){$double=match($class){\Illuminate\Contracts\Queue\Job::class=>new RecordingJob,\Illuminate\Bus\Batch::class=>new RecordingBatch,\Illuminate\Bus\BatchRepository::class=>new RecordingRepository,default=>throw new \RuntimeException('Unexpected double.')};$GLOBALS['doubles'][]=$double;return$double;}}
class_alias(Double::class,'JMac\Testing\Double');require $argv[1].'/CallQueuedHandlerTest.php';
$methods=['testBatchJobIsRecordedWhenDeletedDueToMissingModel','testBatchJobIsRecordedAsFailedWhenModelIsMissing'];$cases=[];
foreach($methods as$method){$batchCalls=[];$finds=[];$doubles=[];$test=new \Illuminate\Tests\Integration\Queue\CallQueuedHandlerTest;$failure=null;
 try{$test->$method();}catch(\Throwable$error){if(!$test->expectedException||!$error instanceof$test->expectedException)throw$error;$failure=(new \ReflectionClass($error))->getShortName();}
 if($test->expectedException&&!$failure)throw new \RuntimeException('Expected restoration error was not thrown.');foreach($doubles as$double)$double->verify();
 $job=null;foreach($doubles as$double)if($double instanceof RecordingJob)$job=$double;
 $cases[]=['source'=>$method,'finds'=>$finds,'batchCalls'=>$batchCalls,'error'=>$failure,'job'=>$job?['deleted'=>$job->isDeleted(),'released'=>$job->isReleased(),'failed'=>$job->hasFailed()]:null];
}
class MissingBatchCommand {use \Illuminate\Bus\Batchable;public function __wakeup(){throw new \Illuminate\Database\Eloquent\ModelNotFoundException('restore');}}
class MissingPlainCommand {public function __wakeup(){throw new \Illuminate\Database\Eloquent\ModelNotFoundException('restore');}}
class PayloadJob extends \Illuminate\Queue\Jobs\FakeJob {
 public function __construct(private $batchId,private $identifier,private string $commandClass){}
 public function payload(){return['deleteWhenMissingModels'=>true,'data'=>['batchId'=>$this->batchId]];}public function uuid(){return$this->identifier;}public function resolveQueuedJobClass(){return$this->commandClass;}
}
foreach([null,'','0','batch',42]as$batchId)foreach([null,'','uuid']as$uuid)foreach([false,true]as$bound)foreach([false,true]as$batchable){
 $batchCalls=[];$finds=[];$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$repository=new RecordingRepository;$batch=new RecordingBatch;
 $records=$bound&&$batchable&&is_string($batchId)&&$batchId!==''&&is_string($uuid)&&$uuid!=='';
 if($bound)$container->instance(\Illuminate\Bus\BatchRepository::class,$repository);if($records){$repository->expects('find')->with($batchId)->returns($batch);$batch->expects('recordSuccessfulJob')->with($uuid);}
 $class=$batchable?MissingBatchCommand::class:MissingPlainCommand::class;$job=new PayloadJob($batchId,$uuid,$class);(new \Illuminate\Queue\CallQueuedHandler(new \Illuminate\Bus\Dispatcher($container),$container))->call($job,['command'=>serialize(new$class)]);$repository->verify();$batch->verify();
 $cases[]=['source'=>'missing-success-values','batchId'=>$batchId,'uuid'=>$uuid,'bound'=>$bound,'batchable'=>$batchable,'finds'=>$finds,'batchCalls'=>$batchCalls,'deleted'=>$job->isDeleted(),'failed'=>$job->hasFailed()];
}
foreach([null,'','0','batch',42]as$batchId)foreach(['','uuid']as$uuid)foreach([false,true]as$bound){
 $batchCalls=[];$finds=[];$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$repository=new RecordingRepository;$batch=new RecordingBatch;$original=new \LogicException('original');$failure=null;
 $records=$bound&&is_string($batchId)&&$batchId!==''&&$uuid!=='';if($bound)$container->instance(\Illuminate\Bus\BatchRepository::class,$repository);if($records){$repository->expects('find')->with($batchId)->returns($batch);$batch->expects('recordFailedJob')->with($uuid,$original);}
 try{(new \Illuminate\Queue\CallQueuedHandler(new \Illuminate\Bus\Dispatcher($container),$container))->failed(['batchId'=>$batchId,'command'=>serialize(new MissingBatchCommand)],$original,$uuid);}catch(\Illuminate\Database\Eloquent\ModelNotFoundException$error){$failure=$error->getMessage();}
 $repository->verify();$batch->verify();$cases[]=['source'=>'missing-failure-values','batchId'=>$batchId,'uuid'=>$uuid,'bound'=>$bound,'finds'=>$finds,'batchCalls'=>$batchCalls,'restorationError'=>$failure];
}
\Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication(null);\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
