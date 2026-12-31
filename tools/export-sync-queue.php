<?php
namespace LaravelDotnetReference;
$uriIdentifierReplay=true;
require __DIR__.'/export-uri-query-interactions.php';
foreach ($manifest['fixtures']['sync-queue']['installedFiles'] as $file=>$hash)
    if (hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash) throw new \RuntimeException('Installed queue source differs from pin: '.$file);
\Illuminate\Support\Carbon::setTestNow('2020-02-29T12:34:56.000000+00:00');
function syncName($value) { $name=is_object($value)?get_class($value):$value;$position=strrpos($name,'\\');return $position===false?$name:substr($name,$position+1); }
function syncSnapshot($job) {
    $payload=$job->payload();unset($payload['uuid'],$payload['createdAt']);
    if (isset($payload['data']['command'])) $payload['data']['command']='serialized-command';
    return ['queue'=>$job->getQueue(),'connection'=>$job->getConnectionName(),'attempts'=>$job->attempts(),'id'=>$job->getJobId(),'deleted'=>$job->isDeleted(),'released'=>$job->isReleased(),'failed'=>$job->hasFailed(),'data'=>$payload['data']??null];
}
class ObservedQueueEvents extends \Illuminate\Events\Dispatcher {
    public function dispatch($event,$payload=[],$halt=false) {
        if (is_object($event) && isset($event->job)) $GLOBALS['events'][]=['op'=>'event','class'=>syncName($event),'job'=>syncSnapshot($event->job),'duration'=>isset($event->duration)?(is_float($event->duration)?'float':get_debug_type($event->duration)):null,'exception'=>isset($event->exception)?syncName($event->exception):null,'successful'=>method_exists($event,'successful')?$event->successful():null];
        return parent::dispatch($event,$payload,$halt);
    }
}
class ObservedSyncQueue extends \Illuminate\Queue\SyncQueue {
    public function __construct($dispatchAfterCommit=false) { parent::__construct($dispatchAfterCommit);$GLOBALS['events'][]=['op'=>'new-queue','afterCommit'=>$dispatchAfterCommit]; }
    public static function createPayloadUsing($callback) { parent::createPayloadUsing($callback);if ($callback!==null) $GLOBALS['events'][]=['op'=>'payload-hook']; }
    public function push($job,$data='',$queue=null) {
        $GLOBALS['events'][]=['op'=>'push','class'=>syncName($job),'kind'=>is_string($job)?'handler':'command','data'=>$data,'queue'=>$queue,'transactions'=>$this->container->bound('db.transactions'),'mode'=>is_object($job)?($job->mode??null):null];
        try { $result=parent::push($job,$data,$queue);$GLOBALS['events'][]=['op'=>'push-result','result'=>$result];return $result; }
        catch (\Throwable $error) { $GLOBALS['events'][]=['op'=>'push-error','class'=>syncName($error),'message'=>$error->getMessage()];throw $error; }
        finally {
            if (isset($_SERVER['__sync.test'])) $GLOBALS['events'][]=['op'=>'fired','job'=>syncSnapshot($_SERVER['__sync.test'][0]),'data'=>$_SERVER['__sync.test'][1]];
            if (isset($_SERVER['__sync.failed'])) $GLOBALS['events'][]=['op'=>'failed-callback','value'=>$_SERVER['__sync.failed']];
        }
    }
}
class TransactionExpectation {
    public bool $called=false,$forbidden=false;
    public function __construct(public string $method) {}
    public function returns($value) { if ($value!==null) throw new \RuntimeException('Unexpected transaction return.');return $this; }
    public function never() { $this->forbidden=true;return $this; }
}
class RecordingTransactions extends \Illuminate\Database\DatabaseTransactionsManager {
    public array $expectations=[];
    public function __construct() { parent::__construct();$GLOBALS['transactionDoubles'][]=$this; }
    public function expects($method) { $expectation=new TransactionExpectation($method);$this->expectations[]=$expectation;return $expectation; }
    private function record($method) {
        foreach ($this->expectations as $expectation) if ($expectation->method===$method && !$expectation->called && !$expectation->forbidden) { $expectation->called=true;$GLOBALS['events'][]=['op'=>'transaction-callback','kind'=>$method];return null; }
        throw new \RuntimeException('Unexpected transaction callback: '.$method);
    }
    public function addCallback($callback) { return $this->record('addCallback'); }
    public function addCallbackForRollback($callback) { return $this->record('addCallbackForRollback'); }
}
class SyncDouble { public static function for($class) { if ($class!==\Illuminate\Database\DatabaseTransactionsManager::class) throw new \RuntimeException('Unexpected transaction double.');return new RecordingTransactions; } }
class_alias(SyncDouble::class,'JMac\Testing\Double');eval('namespace JMac\Testing\Integrations\PHPUnit; trait VerifiesDoubles {}');
$source=file_get_contents($argv[1].'/QueueSyncQueueTest.php');
$source=str_replace('use Illuminate\Queue\SyncQueue;','use LaravelDotnetReference\ObservedSyncQueue as SyncQueue;',$source);
$source=str_replace('use Illuminate\Events\Dispatcher as EventsDispatcher;','use LaravelDotnetReference\ObservedQueueEvents as EventsDispatcher;',$source);
$source=str_replace('\Illuminate\Events\Dispatcher::class','\LaravelDotnetReference\ObservedQueueEvents::class',$source);
file_put_contents($argv[1].'/ReplaySyncQueueTest.php',$source);require $argv[1].'/ReplaySyncQueueTest.php';
$methods=array_values(array_filter(get_class_methods(\Illuminate\Tests\Queue\QueueSyncQueueTest::class),fn($method)=>str_starts_with($method,'test')));$cases=[];
foreach ($methods as $method) {
    $events=[];$transactionDoubles=[];unset($_SERVER['__sync.test'],$_SERVER['__sync.failed']);$test=new \Illuminate\Tests\Queue\QueueSyncQueueTest;
    try { $test->$method();foreach ($transactionDoubles as $double) foreach ($double->expectations as $expectation) if (!$expectation->forbidden && !$expectation->called) throw new \RuntimeException('Unreached original transaction expectation.'); }
    finally { (new \ReflectionMethod($test,'tearDown'))->invoke($test); }
    $cases[]=['source'=>$method,'events'=>$events];
}
eval('namespace Illuminate\Tests\Queue;
class StateSyncCommand implements \\Illuminate\\Contracts\\Queue\\ShouldQueue {
 use \\Illuminate\\Queue\\InteractsWithQueue; public $mode="success";
 public function handle() {
  $_SERVER["__sync.test"]=[$this->job,"command-data"];
  if ($this->mode==="release") $this->job->release(10);
  if ($this->mode==="delete" || $this->mode==="delete-throw") $this->job->delete();
  if ($this->mode==="fail") $this->job->fail();
  if (in_array($this->mode,["throw","delete-throw","failed-throws"],true)) throw new \\LogicException("work");
 }
 public function failed($error) { $_SERVER["__sync.failed"]=$error?->getMessage()??"manual";if ($this->mode==="failed-throws") throw new \\LogicException("failure-callback"); }
}
class BeforeCommitSyncCommand extends StateSyncCommand implements \\Illuminate\\Contracts\\Queue\\ShouldQueueAfterCommit { public $afterCommit=false; }
class AfterCommitSyncCommand extends StateSyncCommand { public $afterCommit=true; }
');
foreach (['success','release','delete','fail','throw','delete-throw','failed-throws'] as $mode) {
    $events=[];unset($_SERVER['__sync.test'],$_SERVER['__sync.failed']);ObservedSyncQueue::createPayloadUsing(null);
    $queue=new ObservedSyncQueue;$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$container->instance(\Illuminate\Contracts\Container\Container::class,$container);$container->bind(\Illuminate\Contracts\Bus\Dispatcher::class,fn()=>new \Illuminate\Bus\Dispatcher($container));$dispatcher=new ObservedQueueEvents($container);$container->instance('events',$dispatcher);$container->instance(\Illuminate\Contracts\Events\Dispatcher::class,$dispatcher);$queue->setContainer($container);
    $command=new \Illuminate\Tests\Queue\StateSyncCommand;$command->mode=$mode;
    try { $queue->push($command); } catch (\Throwable) {}
    $cases[]=['source'=>'job-state-values','events'=>$events];
}
foreach (['before','after'] as $phase) {
    $events=[];unset($_SERVER['__sync.test'],$_SERVER['__sync.failed']);ObservedSyncQueue::createPayloadUsing(null);
    $queue=new ObservedSyncQueue;$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$container->instance(\Illuminate\Contracts\Container\Container::class,$container);$container->bind(\Illuminate\Contracts\Bus\Dispatcher::class,fn()=>new \Illuminate\Bus\Dispatcher($container));$dispatcher=new ObservedQueueEvents($container);$container->instance('events',$dispatcher);$container->instance(\Illuminate\Contracts\Events\Dispatcher::class,$dispatcher);$queue->setContainer($container);
    $events[]=['op'=>'setup-listener','phase'=>$phase];$dispatcher->listen($phase==='before'?\Illuminate\Queue\Events\JobProcessing::class:\Illuminate\Queue\Events\JobProcessed::class,fn()=>throw new \LogicException($phase));
    try { $queue->push(new \Illuminate\Tests\Queue\StateSyncCommand); } catch (\Throwable) {}
    $cases[]=['source'=>'job-event-exceptions','events'=>$events];
}
foreach ([[true,\Illuminate\Tests\Queue\StateSyncCommand::class,true],[true,\Illuminate\Tests\Queue\BeforeCommitSyncCommand::class,false],[false,\Illuminate\Tests\Queue\AfterCommitSyncCommand::class,true]] as [$afterCommit,$class,$deferred]) {
    $events=[];$transactionDoubles=[];unset($_SERVER['__sync.test'],$_SERVER['__sync.failed']);ObservedSyncQueue::createPayloadUsing(null);
    $queue=new ObservedSyncQueue($afterCommit);$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$container->instance(\Illuminate\Contracts\Container\Container::class,$container);$container->bind(\Illuminate\Contracts\Bus\Dispatcher::class,fn()=>new \Illuminate\Bus\Dispatcher($container));$manager=new RecordingTransactions;if ($deferred) $manager->expects('addCallback')->returns(null);$container->instance('db.transactions',$manager);$queue->setContainer($container);
    $queue->push(new $class);foreach ($manager->expectations as $expectation) if (!$expectation->called) throw new \RuntimeException('Expected deferred dispatch was not registered.');
    $cases[]=['source'=>'after-commit-precedence','events'=>$events];
}
\Illuminate\Container\Container::setInstance(null);
\Illuminate\Support\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
