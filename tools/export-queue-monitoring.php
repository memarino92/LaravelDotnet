<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['queue-monitoring']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class MonitorTrace {public static array $calls=[],$rows=[],$events=[];public static string $policy='';}
class MonitorQueue extends \Illuminate\Queue\NullQueue {
    public function __construct(private string $connection){}
    private function metric($method,$queue){
        if(MonitorTrace::$policy==='failed-metric'&&$method==='delayedSize'){MonitorTrace::$calls[]=['kind'=>$method,'connection'=>$this->connection,'queue'=>$queue,'error'=>'metric unavailable'];throw new \RuntimeException('metric unavailable');}
        $value=match($method){'size'=>match(MonitorTrace::$policy){'threshold'=>1000,'over'=>1001,default=>$queue==='high'?1001:999},'pendingSize'=>4,'delayedSize'=>3,'reservedSize'=>2,'creationTimeOfOldestPendingJob'=>match(MonitorTrace::$policy){'age-future'=>1767225660,'age-now'=>1767225600,'age-zero'=>0,'age-year'=>1735689600,'age-month'=>1764547200,'age-month-overflow'=>1769817600,default=>1767225540}};
        if(in_array(MonitorTrace::$policy,['missing-metrics','missing-metrics-text'])&&$method!=='size')$value=null;
        MonitorTrace::$calls[]=['kind'=>$method,'connection'=>$this->connection,'queue'=>$queue,'result'=>$value];return$value;
    }
    public function size($queue=null){return$this->metric('size',$queue);}
    public function pendingSize($queue=null){return$this->metric('pendingSize',$queue);}
    public function delayedSize($queue=null){return$this->metric('delayedSize',$queue);}
    public function reservedSize($queue=null){return$this->metric('reservedSize',$queue);}
    public function creationTimeOfOldestPendingJob($queue=null){return$this->metric('creationTimeOfOldestPendingJob',$queue);}
}
class MonitorManager extends \Illuminate\Queue\QueueManager {
    public function __construct(){}
    public function connection($name=null){MonitorTrace::$calls[]=['kind'=>'connection','name'=>$name];return new MonitorQueue($name);}
}
class ObservedMonitorCommand extends \Illuminate\Queue\Console\MonitorCommand {
    protected function parseQueues($queues){return tap(parent::parseQueues($queues),fn($rows)=>MonitorTrace::$rows=$rows->all());}
}
$cases=[];\Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');
foreach(['below','threshold','over','multiple','duplicates','whitespace','empty-segments','colon-queue','zero-queue','zero-threshold','text','missing-metrics','failed-metric','failed-event','age-future','age-now','age-zero','age-year','age-month','age-month-overflow','missing-metrics-text']as$name){
    \Illuminate\Support\Carbon::setTestNow($name==='age-month-overflow'?'2026-02-28 00:00:00 UTC':'2026-01-01 00:00:00 UTC');
    MonitorTrace::$policy=$name;MonitorTrace::$calls=[];MonitorTrace::$rows=[];MonitorTrace::$events=[];
    $input=['queues'=>'emails','--json'=>true];
    if($name==='multiple')$input['queues']='emails,database:high';
    elseif($name==='duplicates')$input['queues']='high,high';
    elseif($name==='whitespace')$input['queues']=' emails, redis:high';
    elseif($name==='empty-segments')$input['queues']='emails,,redis:';
    elseif($name==='colon-queue')$input['queues']='redis:tenant:emails';
    elseif($name==='zero-queue')$input['queues']='0';
    elseif($name==='zero-threshold')$input['--max']=0;
    elseif($name==='text'||str_starts_with($name,'age-')||$name==='missing-metrics-text')unset($input['--json']);
    elseif($name==='failed-event')$input['queues']='high,high';
    $app=new RetryReferenceApplication;$app['config']=new \Illuminate\Config\Repository(['queue'=>['default'=>'redis']]);
    $events=new \Illuminate\Events\Dispatcher($app);$events->listen(\Illuminate\Queue\Events\QueueBusy::class,function($event)use($name){MonitorTrace::$events[]=['connection'=>$event->connectionName,'queue'=>$event->queue,'size'=>$event->size];if($name==='failed-event')throw new \RuntimeException('listener failed');});
    $command=new ObservedMonitorCommand(new MonitorManager,$events);$command->setLaravel($app);$output=new \Symfony\Component\Console\Output\BufferedOutput;$code=null;$error=null;
    $boundInput=new \Symfony\Component\Console\Input\ArrayInput($input);
    try{$code=$command->run($boundInput,$output);}catch(\RuntimeException $failure){$error=$failure->getMessage();if(!in_array($name,['failed-metric','failed-event']))throw$failure;}
    $rows=array_map(function($row){$row['status']=str_contains($row['status'],'ALERT')?'ALERT':'OK';return$row;},MonitorTrace::$rows);
    $cases[]=['name'=>$name,'input'=>$input,'now'=>\Illuminate\Support\Carbon::now()->getTimestamp(),'max'=>$boundInput->getOption('max'),'rows'=>$rows,'calls'=>MonitorTrace::$calls,'events'=>MonitorTrace::$events,'output'=>$output->fetch(),'exitCode'=>$code,'error'=>$error];
}
\Illuminate\Support\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['reference'=>'Twenty-one production MonitorCommand observations; no dedicated upstream monitor unit test exists in the pinned tree. The native command parses names, reads all metrics, formats output and dispatches real QueueBusy events. Only transport metrics, manager resolution and event failures are observed boundaries. Text cases include unavailable metrics and calendar-relative ages.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
