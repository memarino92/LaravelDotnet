<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29'||!in_array('sqlite',\PDO::getAvailableDrivers(),true))throw new \RuntimeException('Pinned PHP with PDO SQLite required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['batch-repository']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
$connection=new \Illuminate\Database\SQLiteConnection(new \PDO('sqlite::memory:'));
$connection->statement('CREATE TABLE job_batches (id TEXT PRIMARY KEY,name TEXT,total_jobs INTEGER,pending_jobs INTEGER,failed_jobs INTEGER,failed_job_ids TEXT,options TEXT,created_at INTEGER,cancelled_at INTEGER,finished_at INTEGER)');
$queue=new class implements \Illuminate\Contracts\Queue\Factory {public function connection($name=null){throw new \RuntimeException('No dispatch in repository reference.');}};
$repository=new \Illuminate\Bus\DatabaseBatchRepository(new \Illuminate\Bus\BatchFactory($queue),$connection,'job_batches');
function state($batch){return$batch?['id'=>$batch->id,'name'=>$batch->name,'total'=>$batch->totalJobs,'pending'=>$batch->pendingJobs,'failed'=>$batch->failedJobs,'failedIds'=>$batch->failedJobIds,'options'=>$batch->options,'created'=>$batch->createdAt->getTimestamp(),'cancelled'=>$batch->cancelledAt!==null,'finished'=>$batch->finishedAt!==null]:null;}
function insert($connection,$id,$created=100){$connection->table('job_batches')->insert(['id'=>$id,'name'=>'reference','total_jobs'=>0,'pending_jobs'=>0,'failed_jobs'=>0,'failed_job_ids'=>'[]','options'=>serialize(['allowFailures'=>true,'nested'=>['value'=>42]]),'created_at'=>$created,'cancelled_at'=>null,'finished_at'=>null]);}
$cases=[];
foreach([0,1,3]as$total){
 $connection->table('job_batches')->delete();insert($connection,'batch');$events=[];
 $operations=[['increment',$total],['fail','a'],['fail','a'],['fail','b'],['success','a'],['success','not-failed'],['finish'],['increment',2],['cancel'],['delete']];
 foreach($operations as$operation){$counts=null;switch($operation[0]){case'increment':$repository->incrementTotalJobs('batch',$operation[1]);break;case'fail':$counts=$repository->incrementFailedJobs('batch',$operation[1]);break;case'success':$counts=$repository->decrementPendingJobs('batch',$operation[1]);break;case'finish':$repository->markAsFinished('batch');break;case'cancel':$repository->cancel('batch');break;case'delete':$repository->delete('batch');break;}
 $events[]=['operation'=>$operation,'counts'=>$counts?['pending'=>$counts->pendingJobs,'failed'=>$counts->failedJobs]:null,'state'=>state($repository->find('batch'))];}
 $cases[]=['source'=>'accounting-sequences','total'=>$total,'events'=>$events];
}
$connection->table('job_batches')->delete();foreach(['a','b','c','d']as$id)insert($connection,$id);
foreach([-1,0,1,2,50]as$limit)foreach([null,'','0','c','z']as$before)$cases[]=['source'=>'pagination','limit'=>$limit,'before'=>$before,'ids'=>array_map(fn($batch)=>$batch->id,$repository->get($limit,$before))];
foreach(['prune','pruneUnfinished','pruneCancelled']as$method)foreach([100,101]as$before){
 $connection->table('job_batches')->delete();foreach(['a','b','c']as$id)insert($connection,$id);
 $connection->table('job_batches')->where('id','a')->update(['finished_at'=>100]);$connection->table('job_batches')->where('id','b')->update(['cancelled_at'=>100,'finished_at'=>100]);
 $count=$repository->$method(\Carbon\CarbonImmutable::createFromTimestamp($before));$cases[]=['source'=>'pruning','method'=>$method,'before'=>$before,'count'=>$count,'remaining'=>array_map(fn($batch)=>$batch->id,$repository->get())];
}
$connection->table('job_batches')->delete();insert($connection,'batch');
try{$repository->transaction(function()use($repository){$repository->incrementTotalJobs('batch',5);throw new \LogicException('rollback');});}catch(\LogicException){}
$cases[]=['source'=>'rollback','state'=>state($repository->find('batch'))];
foreach([null,'a:0:{}','broken','',serialize(false),serialize('text'),serialize(['nested'=>[1,2]])]as$raw){
 $connection->table('job_batches')->delete();insert($connection,'batch');$connection->table('job_batches')->where('id','batch')->update(['options'=>$raw]);$error=null;$options=null;$warnings=[];
 set_error_handler(function($severity,$message)use(&$warnings){$warnings[]=$message;return true;});try{$options=$repository->find('batch')->options;}catch(\Throwable$failure){$error=(new \ReflectionClass($failure))->getShortName();}finally{restore_error_handler();}
 $cases[]=['source'=>'option-storage','raw'=>$raw,'options'=>$options,'error'=>$error,'warnings'=>$warnings];
}
require $argv[1].'/Dispatchable.php';
class Assertions {
 protected function setUp():void{} protected function tearDown():void{}
 public function assertEquals($expected,$actual){if($expected!=$actual)throw new \RuntimeException('Original batch assertion failed.');$GLOBALS['assertions'][]=$actual;}
 public function assertTrue($actual){$this->assertEquals(true,$actual);}public function assertFalse($actual){$this->assertEquals(false,$actual);}public function assertNull($actual){if($actual!==null)throw new \RuntimeException('Original null assertion failed.');$GLOBALS['assertions'][]=null;}
 public function assertIsString($actual){if(!is_string($actual))throw new \RuntimeException('Original string assertion failed.');$GLOBALS['assertions'][]='string';}
}
class_alias(Assertions::class,'PHPUnit\\Framework\\TestCase');eval('namespace JMac\\Testing\\Integrations\\PHPUnit;trait VerifiesDoubles {}');
require $argv[1].'/BusBatchTest.php';
$db=new \Illuminate\Database\Capsule\Manager;$db->addConnection(['driver'=>'sqlite','database'=>':memory:']);$db->setAsGlobal();
$db->getConnection()->statement('CREATE TABLE job_batches (id TEXT PRIMARY KEY,name TEXT,total_jobs INTEGER,pending_jobs INTEGER,failed_jobs INTEGER,failed_job_ids TEXT,options TEXT,created_at INTEGER,cancelled_at INTEGER,finished_at INTEGER)');
\Illuminate\Container\Container::setInstance(new \Illuminate\Container\Container);
$originalMethods=['test_processed_jobs_can_be_calculated','test_batch_can_be_cancelled','test_batch_can_be_deleted','test_batch_state_can_be_inspected'];
foreach($originalMethods as$method){$assertions=[];(new \Illuminate\Tests\Bus\BusBatchTest)->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];}
\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>$originalMethods,'reference'=>'DatabaseBatchRepository against SQLite','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
