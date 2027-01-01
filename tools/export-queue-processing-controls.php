<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['queue-processing-controls']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class ControlStore extends \Illuminate\Cache\ArrayStore {
    public array $calls=[];
    public function put($key,$value,$seconds){$this->calls[]=['kind'=>'put','key'=>$key,'value'=>$value,'seconds'=>$seconds];return parent::put($key,$value,$seconds);}
    public function forget($key){$this->calls[]=['kind'=>'forget','key'=>$key];return parent::forget($key);}
    public function signals(){return(object)array_map(fn($row)=>$row['value'],$this->storage);}
}
$cases=[];
foreach(['pause','resume']as$operation)foreach(['missing','empty','zero','default','qualified','zero-component','empty-component','empty-connection','colons','whitespace','all','all-named','disabled','disabled-all','listener-failure']as$name){
    $argument=match($name){'missing','all','disabled-all'=>null,'empty'=>'','zero'=>'0','qualified','all-named'=>'database:emails','zero-component'=>'database:0','empty-component'=>'database:','empty-connection'=>':emails','colons'=>'database:tenant:emails','whitespace'=>' emails ',default=>'emails'};
    $all=in_array($name,['all','all-named','disabled-all']);$enabled=!in_array($name,['disabled','disabled-all']);
    \Illuminate\Queue\Worker::$pausable=$enabled;$store=new ControlStore;$cache=new \Illuminate\Cache\Repository($store);
    if($operation==='resume'){$cache->forever('illuminate:queues:paused',true);$cache->forever('illuminate:queue:paused:redis:emails',true);$cache->forever('illuminate:queue:paused:database:emails',true);}
    $initial=$store->signals();$store->calls=[];$events=[];
    $app=new RetryReferenceApplication;$app['config']=new \Illuminate\Config\Repository(['queue'=>['default'=>'redis']]);
    $app['cache']=new class($cache) implements \Illuminate\Contracts\Cache\Factory {public function __construct(private $cache){}public function store($name=null){return$this->cache;}};
    $dispatcher=new \Illuminate\Events\Dispatcher($app);$app['events']=$dispatcher;
    foreach([\Illuminate\Queue\Events\QueuePaused::class,\Illuminate\Queue\Events\QueueResumed::class,\Illuminate\Queue\Events\QueuesPaused::class,\Illuminate\Queue\Events\QueuesResumed::class]as$type)
        $dispatcher->listen($type,function($event)use(&$events,$store,$name){$events[]=['type'=>class_basename($event),'data'=>(object)get_object_vars($event),'signals'=>$store->signals()];if($name==='listener-failure')throw new \RuntimeException('listener failed');});
    $manager=new \Illuminate\Queue\QueueManager($app);$app->instance(\Illuminate\Contracts\Queue\Factory::class,$manager);
    $command=$operation==='pause'?new \Illuminate\Queue\Console\PauseCommand:new \Illuminate\Queue\Console\ResumeCommand;$command->setLaravel($app);
    $input=[];if($argument!==null)$input['queue']=$argument;if($all)$input['--all']=true;
    $output=new \Symfony\Component\Console\Output\BufferedOutput;$code=null;$error=null;
    try{$code=$command->run(new \Symfony\Component\Console\Input\ArrayInput($input),$output);}catch(\RuntimeException $failure){$error=$failure->getMessage();if($name!=='listener-failure')throw$failure;}
    $cases[]=['operation'=>$operation,'name'=>$name,'queue'=>$argument,'all'=>$all,'enabled'=>$enabled,'initial'=>$initial,'calls'=>$store->calls,'signals'=>$store->signals(),'events'=>$events,'output'=>$output->fetch(),'exitCode'=>$code,'error'=>$error];
}
\Illuminate\Queue\Worker::$pausable=true;
file_put_contents($argv[2],json_encode(['reference'=>'Thirty production PauseCommand/ResumeCommand observations using the real manager, parser, cache repository/array store and events. No dedicated upstream command test exists in the pinned tree; the separate queue-pause-resume suite runs all 17 original manager methods. Observed store calls and event-time state validate guards, parsing, global/individual isolation and failure ordering.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
