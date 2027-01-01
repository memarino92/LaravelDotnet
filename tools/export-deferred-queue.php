<?php
namespace LaravelDotnetReference;
$deferredQueueReplay=true;
require __DIR__.'/export-deferred-completion.php';
foreach($manifest['fixtures']['deferred-queue']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class DeferredQueueTrace { public array $handled=[]; }
class DeferredQueueCommand implements \Illuminate\Contracts\Queue\ShouldQueue {
    public static int $captures=0;
    public function __construct(public string $value) {}
    public function __serialize() { self::$captures++;return ['value'=>$this->value]; }
    public function __unserialize(array $data) { $this->value=$data['value']; }
    public function handle(DeferredQueueTrace $trace) { $trace->handled[]=$this->value; }
}
$cases=[];
foreach(['push','later','bulk','filtered','always','forget','after-commit','rollback']as$name) {
    $host=new DeferredTestHost;$app=$host->app;$trace=new DeferredQueueTrace;$app->instance(DeferredQueueTrace::class,$trace);
    $callbacks=$app->make(\Illuminate\Support\Defer\DeferredCallbackCollection::class);
    $queue=(new \Illuminate\Queue\Connectors\DeferredConnector)->connect(['after_commit'=>in_array($name,['after-commit','rollback'])]);$queue->setContainer($app);$queue->setConnectionName('deferred');
    $transactions=new \Illuminate\Database\DatabaseTransactionsManager;$app->instance('db.transactions',$transactions);
    $command=new DeferredQueueCommand('initial');DeferredQueueCommand::$captures=0;$payloads=0;
    \Illuminate\Queue\Queue::createPayloadUsing(function()use(&$payloads){$payloads++;return [];});
    try {
        if($name==='bulk') { $queue->bulk([$command,$command],'','mail');$returned=null; }
        elseif($name==='later') $returned=$queue->later(new \stdClass,$command,'','mail');
        else $returned=$queue->push($command,'','mail');
        if($name==='always')$returned->always();
        if($name==='forget') { $returned->name('cancelled');$callbacks->forget('cancelled'); }
        $snapshot=function()use($callbacks,&$payloads,$trace){return ['callbacks'=>count($callbacks),'payloads'=>$payloads,'captures'=>DeferredQueueCommand::$captures,'handled'=>$trace->handled];};
        $before=$snapshot();$command->value='changed';
        if(in_array($name,['after-commit','rollback']))$transactions->begin('test',1);
        if(in_array($name,['filtered','always']))$callbacks->invokeWhen(fn($callback)=>$callback->always);else$callbacks->invoke();
        $afterDrain=$snapshot();$command->value='committed';
        if($name==='after-commit')$transactions->commit('test',1,0);elseif($name==='rollback')$transactions->rollback('test',0);
        $cases[]=['name'=>$name,'returnedCallback'=>$returned instanceof \Illuminate\Support\Defer\DeferredCallback,'before'=>$before,'afterDrain'=>$afterDrain,'afterTransaction'=>$snapshot(),'size'=>$queue->size('mail'),'pop'=>$queue->pop('mail'),'raw'=>$queue->pushRaw('invalid','mail')];
    } finally { \Illuminate\Queue\Queue::createPayloadUsing(null); }
}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned production DeferredConnector/DeferredQueue observations through SyncQueue, native transactions and deferred lifecycle; not original unit-test methods. Captures count native command serialization.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
