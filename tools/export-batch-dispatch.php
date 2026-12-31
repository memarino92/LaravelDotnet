<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29'||!in_array('sqlite',\PDO::getAvailableDrivers(),true))throw new \RuntimeException('Pinned PHP with SQLite required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['batch-dispatch']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
require $argv[1].'/Dispatchable.php';
function state($batch){return['total'=>$batch->totalJobs,'pending'=>$batch->pendingJobs,'failed'=>$batch->failedJobs,'failedIds'=>$batch->failedJobIds,'finished'=>$batch->finished(),'cancelled'=>$batch->cancelled()];}
function callback($kind,$batch,$error){$GLOBALS['trace'][]=[$kind,state($batch),$error?->getMessage()];}
function progress($batch,$error=null){callback('progress',$batch,$error);}function then($batch,$error=null){callback('then',$batch,$error);}function failure($batch,$error=null){callback('failure',$batch,$error);}function caught($batch,$error=null){callback('catch',$batch,$error);}function finalCallback($batch,$error=null){callback('finally',$batch,$error);}
class Command {public $label='job';use \Illuminate\Bus\Batchable,\Illuminate\Bus\Queueable;}
function setup(){
 $container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$events=new \Illuminate\Events\Dispatcher;$container->instance(\Illuminate\Contracts\Events\Dispatcher::class,$events);
 foreach([\Illuminate\Bus\Events\BatchStarted::class,\Illuminate\Bus\Events\BatchFinished::class,\Illuminate\Bus\Events\BatchCanceled::class]as$type)$events->listen($type,function($event){$GLOBALS['events'][]=[(new \ReflectionClass($event))->getShortName(),state($event->batch),($event->exception??null)?->getMessage()];});
 $connection=new \Illuminate\Database\SQLiteConnection(new \PDO('sqlite::memory:'));$connection->statement('CREATE TABLE job_batches (id TEXT PRIMARY KEY,name TEXT,total_jobs INTEGER,pending_jobs INTEGER,failed_jobs INTEGER,failed_job_ids TEXT,options TEXT,created_at INTEGER,cancelled_at INTEGER,finished_at INTEGER)');
 $queue=new \Illuminate\Support\Testing\Fakes\QueueFake($container);$repository=new \Illuminate\Bus\DatabaseBatchRepository(new \Illuminate\Bus\BatchFactory($queue),$connection,'job_batches');return[$container,$repository,$queue];
}
$cases=[];
foreach([false,true]as$allow)foreach([['success','success'],['fail','fail'],['fail','success'],['success','fail']]as$sequence){
 [$container,$repository,$queue]=setup();$trace=[];$events=[];
 $pending=(new \Illuminate\Bus\PendingBatch($container,collect()))->progress(__NAMESPACE__.'\\progress')->then(__NAMESPACE__.'\\then')->catch(__NAMESPACE__.'\\caught')->finally(__NAMESPACE__.'\\finalCallback')->allowFailures($allow?[__NAMESPACE__.'\\failure']:false);
 $batch=$repository->store($pending)->add([new Command,new Command]);$steps=[['state'=>state($batch),'trace'=>$trace,'events'=>$events]];
 foreach($sequence as$index=>$op){if($op==='success')$batch->recordSuccessfulJob('job');else$batch->recordFailedJob('job',new \RuntimeException('failure-'.$index));$steps[]=['state'=>state($batch->fresh()),'trace'=>$trace,'events'=>$events];}
 $cases[]=['source'=>'accounting-callbacks','allow'=>$allow,'sequence'=>$sequence,'steps'=>$steps];
}
foreach([null,'batch-queue']as$queueName){
 [$container,$repository,$queue]=setup();$trace=[];$events=[];$pending=(new \Illuminate\Bus\PendingBatch($container,collect()))->onConnection('batch-connection');if($queueName!==null)$pending->onQueue($queueName);
 $head=(new Command)->onQueue('custom-queue');$tail=new Command;$batch=$repository->store($pending)->add([[$head,$tail]]);
 $restored=unserialize($head->chained[0]);$cases[]=['source'=>'chain-routing','queue'=>$queueName,'state'=>state($batch),'headQueue'=>$head->queue,'headChainQueue'=>$head->chainQueue,'headConnection'=>$head->connection,'tailBatchMatches'=>$restored->batchId===$batch->id,'headBatchMatches'=>$head->batchId===$batch->id,'chainCount'=>count($head->chained)];
}
eval('namespace Illuminate\\Bus;function dispatch($job){$GLOBALS["dispatched"][]=$job;}');
foreach([null,'','0','own']as$ownQueue){
 $head=new Command;$first=new Command;$first->label='first';$first->queue=$ownQueue;$first->connection=$ownQueue;$tail=new Command;$tail->label='last';$front=new Command;$front->label='front';
 $head->chain([$first])->prependToChain($front)->appendToChain($tail);$first->label='mutated';$head->chainQueue='fallback';$head->chainConnection='fallback-connection';$head->chainCatchCallbacks=[__NAMESPACE__.'\\caught'];
 $dispatched=[];$head->dispatchNextJobInChain();$front=array_shift($dispatched);$dispatched=[];$front->dispatchNextJobInChain();$next=array_shift($dispatched);
 $cases[]=['source'=>'chain-edits','ownQueue'=>$ownQueue,'frontLabel'=>$front->label,'nextLabel'=>$next->label,'nextQueue'=>$next->queue,'nextConnection'=>$next->connection,'remaining'=>count($next->chained),'catchCount'=>count($next->chainCatchCallbacks),'headRemaining'=>count($head->chained),'chainQueue'=>$next->chainQueue,'chainConnection'=>$next->chainConnection];
}
\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['reference'=>'Native Batch with SQLite repository and QueueFake','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
