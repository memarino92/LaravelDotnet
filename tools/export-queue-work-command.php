<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-work-command']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class WorkCommandWorker extends \Illuminate\Queue\Worker {
    public array $observations=[];public $expectedCache;
    public function __construct(){}
    private function observe($method,$connection,$queue,$options){
        if($this->cache!==$this->expectedCache)throw new \RuntimeException('Native command did not install its supplied cache.');
        $this->observations[]=['method'=>$method,'connection'=>$connection,'queue'=>$queue,'name'=>$this->name,'cacheSame'=>true,'options'=>get_object_vars($options)];
    }
    public function daemon($connectionName,$queue,\Illuminate\Queue\WorkerOptions $options){$this->observe('daemon',$connectionName,$queue,$options);return 12;}
    public function runNextJob($connectionName,$queue,\Illuminate\Queue\WorkerOptions $options){$this->observe('runNextJob',$connectionName,$queue,$options);}
}
class ObservedWorkCommand extends \Illuminate\Queue\Console\WorkCommand {
    public function selectedQueue($connection){return$this->getQueue($connection);}
    public function executeWorker($connection,$queue){return$this->runWorker($connection,$queue);}
}
$cases=[];
foreach([
    ['defaults',[],[]],
    ['configured-queue',[],['queue'=>'configured']],
    ['explicit-queues',['--queue'=>'high,default'],['queue'=>'configured']],
    ['false-like-zero-queue',['--queue'=>'0'],['queue'=>'configured']],
    ['empty-queue',['--queue'=>''],['queue'=>'configured']],
    ['once',['--once'=>true,'--name'=>'one-job'],[]],
    ['deprecated-daemon',['--daemon'=>true],[]],
    ['deprecated-delay',['--backoff'=>'3','--delay'=>'7'],[]],
    ['backoff-list',['--backoff'=>'2,10,30'],[]],
    ['all-options',['--name'=>'custom','--backoff'=>'9','--memory'=>'25%','--timeout'=>'13','--sleep'=>'2','--tries'=>'5','--force'=>true,'--stop-when-empty'=>true,'--max-jobs'=>'7','--max-time'=>'11','--rest'=>'4','--stop-when-empty-for'=>'6'],[]]
]as[$name,$input,$settings]){
    $worker=new WorkCommandWorker;$cache=new \Illuminate\Cache\Repository(new \Illuminate\Cache\ArrayStore);$worker->expectedCache=$cache;
    $command=new ObservedWorkCommand($worker,$cache);$container=new \Illuminate\Container\Container;
    $container->instance('config',new \Illuminate\Config\Repository(['queue'=>['connections'=>['database'=>$settings]]]));$command->setLaravel($container);
    $command->setInput(new \Symfony\Component\Console\Input\ArrayInput($input,$command->getDefinition()));
    $queue=$command->selectedQueue('database');$status=$command->executeWorker('database',$queue);
    $cases[]=['name'=>$name,'input'=>$input?:new \stdClass,'settings'=>$settings?:new \stdClass,'queue'=>$queue,'status'=>$status,'calls'=>$worker->observations];
}
preg_match_all('/public function (test\w+)\(/',file_get_contents($argv[1].'/WorkCommandTest.php'),$methods);
file_put_contents($argv[2],json_encode(['reference'=>'Ten observations execute the pinned production WorkCommand constructor, Symfony option binding, getQueue, runWorker and gatherWorkerOptions. A worker boundary records polling-mode dispatch and verifies name/options/cache configuration; daemon returns a controlled exit status and one-job polling returns native null. These observations do not execute jobs, console output or the original integration test methods. All original integration methods remain explicitly inventoried for later replay.','remainingMethods'=>$methods[1],'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
