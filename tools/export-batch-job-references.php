<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['batch-job-references']['installedFiles']as$file=>$hash)
 if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Batch reference source differs from pin: '.$file);
function dateValue($value){return$value?->format('Y-m-d\TH:i:s.uP');}
function batchState($batch){return ['id'=>$batch->id,'name'=>$batch->name,'totalJobs'=>$batch->totalJobs,'pendingJobs'=>$batch->pendingJobs,'failedJobs'=>$batch->failedJobs,'failedJobIds'=>$batch->failedJobIds,'options'=>array_map(fn($key,$value)=>['key'=>(string)$key,'value'=>$value],array_keys($batch->options),array_values($batch->options)),'createdAt'=>dateValue($batch->createdAt),'cancelledAt'=>dateValue($batch->cancelledAt),'finishedAt'=>dateValue($batch->finishedAt)];}
function value($value,$receiver=null){
 if($receiver!==null&&$value===$receiver)return ['type'=>'self'];
 if($value instanceof \Illuminate\Support\Testing\Fakes\BatchFake)return ['type'=>'fake-batch','state'=>batchState($value)];
 if($value instanceof \DateTimeInterface)return ['type'=>'date','value'=>dateValue($value)];
 if(is_array($value))return array_map(fn($item)=>value($item,$receiver),$value);
 return$value;
}
function commandState($command){$fake=(new \ReflectionProperty($command,'fakeBatch'))->getValue($command);return ['batchId'=>$command->batchId,'fake'=>$fake?batchState($fake):null];}
function observe($command,$method,$arguments,$invoke){
 $record=$GLOBALS['depth']++===0;try{$result=$invoke();}finally{$GLOBALS['depth']--;}
 if($record){$ordered=[];$reflection=new \ReflectionMethod(NativeBatchable::class,$method);foreach($reflection->getParameters()as$index=>$parameter)$ordered[]=array_key_exists($index,$arguments)?$arguments[$index]:(array_key_exists($parameter->getName(),$arguments)?$arguments[$parameter->getName()]:$parameter->getDefaultValue());
  $GLOBALS['events'][]=['op'=>'call','method'=>$method,'arguments'=>array_map(fn($item)=>value($item),$ordered),'result'=>value($result,$command),'state'=>commandState($command)];}
 return$result;
}
class ObservedFakeBatch extends \Illuminate\Support\Testing\Fakes\BatchFake {
 public function cancel(?\Throwable $exception=null){$result=parent::cancel($exception);$GLOBALS['events'][]=['op'=>'cancel-fake','state'=>batchState($this)];return$result;}
}
$source=file_get_contents(__DIR__.'/reference-validation/vendor/illuminate/bus/Batchable.php');
$source=str_replace(['namespace Illuminate\Bus;','trait Batchable','use Illuminate\Support\Testing\Fakes\BatchFake;'],['namespace LaravelDotnetReference; use Illuminate\Bus\BatchRepository;','trait NativeBatchable','use LaravelDotnetReference\ObservedFakeBatch as BatchFake;'],$source);
eval(substr($source,5));
$methods=['batch','batching','withBatchId','withFakeBatch'];$declaration='namespace LaravelDotnetReference; trait ObservedBatchable {use NativeBatchable {';
foreach($methods as$method)$declaration.=$method.' as private native'.ucfirst($method).';';$declaration.='}';
foreach($methods as$method)$declaration.='public function '.$method.'(...$arguments){return observe($this,"'.$method.'",$arguments,fn()=> $this->native'.ucfirst($method).'(...$arguments));}';$declaration.='}';eval($declaration);
class Assertions {
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original batchable identity/value assertion failed.');}
 public function assertInstanceOf($type,$value){if(!$value instanceof$type)throw new \RuntimeException('Original batchable instance assertion failed.');}
 public function assertTrue($value){$this->assertSame(true,$value);}public function assertFalse($value){$this->assertSame(false,$value);}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
class Expectation {public $id,$result;public int $calls=0;public function with($id){$this->id=$id;return$this;}public function returns($value){$this->result=$value;return$this;}}
class RecordingRepository implements \Illuminate\Bus\BatchRepository {
 public Expectation $expectation;
 public function expects($method){if($method!=='find')throw new \RuntimeException('Unexpected batch lookup method.');return$this->expectation=new Expectation;}
 public function find(string $batchId){$e=$this->expectation;if($batchId!==$e->id||++$e->calls!==1)throw new \RuntimeException('Original batch lookup expectation differs.');$GLOBALS['events'][]=['op'=>'find','id'=>$batchId,'result'=>$e->result];return$e->result;}
 public function get($limit,$before){throw new \RuntimeException('Unexpected batch operation.');}public function store(\Illuminate\Bus\PendingBatch $batch){throw new \RuntimeException('Unexpected batch operation.');}
 public function incrementTotalJobs(string $batchId,int $amount){throw new \RuntimeException('Unexpected batch operation.');}public function decrementPendingJobs(string $batchId,string $jobId){throw new \RuntimeException('Unexpected batch operation.');}
 public function incrementFailedJobs(string $batchId,string $jobId){throw new \RuntimeException('Unexpected batch operation.');}public function markAsFinished(string $batchId){throw new \RuntimeException('Unexpected batch operation.');}
 public function cancel(string $batchId){throw new \RuntimeException('Unexpected batch operation.');}public function delete(string $batchId){throw new \RuntimeException('Unexpected batch operation.');}
 public function transaction(\Closure $callback){throw new \RuntimeException('Unexpected batch operation.');}public function rollBack(){throw new \RuntimeException('Unexpected batch operation.');}
}
class Double {public static function for($type){if($type!==\Illuminate\Bus\BatchRepository::class)throw new \RuntimeException('Unexpected batch repository type.');$repository=new RecordingRepository;$GLOBALS['repositories'][]=$repository;return$repository;}}
class_alias(Double::class,'JMac\Testing\Double');
$source=str_replace('use Illuminate\Bus\Batchable;','use LaravelDotnetReference\ObservedBatchable as Batchable;',file_get_contents($argv[1].'/BusBatchableTest.php'));
file_put_contents($argv[1].'/ReplayBusBatchableTest.php',$source);require $argv[1].'/ReplayBusBatchableTest.php';
\Illuminate\Support\Carbon::setTestNow('2026-01-31T12:00:00+00:00');$originalMethods=[];$cases=[];$class=\Illuminate\Tests\Bus\BusBatchableTest::class;
foreach(get_class_methods($class)as$method)if(str_starts_with($method,'test')){
 $events=[];$depth=0;$repositories=[];(new$class)->$method();foreach($repositories as$repository)if($repository->expectation->calls!==1)throw new \RuntimeException('Original batch lookup was not reached.');
 $originalMethods[]=$method;$cases[]=['source'=>$method,'events'=>$events];
}
$created=\Carbon\CarbonImmutable::now();
$fake=new \Illuminate\Support\Testing\Fakes\BatchFake('lifecycle','name',3,3,1,['failed-1'],['allowFailures'=>true,'progress'=>['callback']],$created);
$freshSame=$fake->fresh()===$fake;$fake->add(null)->add('one')->add(['two','three']);
$fake->recordSuccessfulJob('job');$fake->decrementPendingJobs('job');$fake->recordFailedJob('job',new \Exception);$counts=$fake->incrementFailedJobs('job');
$before=batchState($fake);$fake->delete();$fake->cancel();
$cases[]=['source'=>'fake-lifecycle','freshSame'=>$freshSame,'before'=>$before,'after'=>batchState($fake),'added'=>$fake->added,'deleted'=>$fake->deleted(),'counts'=>['pendingJobs'=>$counts->pendingJobs,'failedJobs'=>$counts->failedJobs],'export'=>value($fake->toArray())];
foreach([-1,0,1,3,8]as$total)foreach([-1,0,1,2,7]as$pending)foreach([-1,0,1]as$failed){
 $batch=new \Illuminate\Support\Testing\Fakes\BatchFake('status','', $total,$pending,$failed,[],[],$created);
 $cases[]=['source'=>'batch-status-values','total'=>$total,'pending'=>$pending,'failed'=>$failed,'processed'=>$batch->processedJobs(),'progress'=>$batch->progress(),'hasFailures'=>$batch->hasFailures(),'finished'=>$batch->finished(),'cancelled'=>$batch->cancelled(),'canceled'=>$batch->canceled()];
}
foreach([null,false,true,0,1,'0','true',[],['callback']]as$option){
 $batch=new \Illuminate\Support\Testing\Fakes\BatchFake('options','',0,0,0,[],['allowFailures'=>$option,'progress'=>$option,'then'=>$option,'catch'=>$option,'failure'=>$option,'finally'=>$option],$created);
 $cases[]=['source'=>'batch-option-values','option'=>$option,'allowsFailures'=>$batch->allowsFailures(),'progress'=>$batch->hasProgressCallbacks(),'then'=>$batch->hasThenCallbacks(),'catch'=>$batch->hasCatchCallbacks(),'failure'=>$batch->hasFailureCallbacks(),'finally'=>$batch->hasFinallyCallbacks()];
}
foreach([-1,0,1,7]as$pending)foreach([-1,0,1,7]as$failed){$counts=new \Illuminate\Bus\UpdatedBatchJobCounts($pending,$failed);$cases[]=['source'=>'updated-count-values','pending'=>$pending,'failed'=>$failed,'all'=>$counts->allJobsHaveRanExactlyOnce()];}
$fake=new \Illuminate\Support\Testing\Fakes\BatchFake('keyed','',0,0,0,[],[],$created);$fake->add(['first'=>'a',4=>'b']);
$cases[]=['source'=>'fake-keyed-jobs','added'=>$fake->added,'total'=>$fake->totalJobs,'pending'=>$fake->pendingJobs];
\Illuminate\Support\Carbon::setTestNow();\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>$originalMethods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
