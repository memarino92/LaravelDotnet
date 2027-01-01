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
    public function duration($milliseconds){return$this->runTimeForHumans(0,$milliseconds/1000);}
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
$pdo=new \PDO('sqlite::memory:');$pdo->exec('CREATE TABLE records (id INTEGER PRIMARY KEY,value TEXT)');$database=new \Illuminate\Database\SQLiteConnection($pdo);
$modifications=[];
foreach([
    'initial'=>fn()=>null,
    'insert'=>fn()=>$database->table('records')->insert(['id'=>1,'value'=>'first']),
    'read'=>fn()=>$database->table('records')->get(),
    'forget'=>fn()=>$database->forgetRecordModificationState(),
    'update-empty'=>fn()=>$database->table('records')->where('id',99)->update(['value'=>'unused']),
    'update-hit'=>fn()=>$database->table('records')->where('id',1)->update(['value'=>'second']),
    'delete-empty'=>fn()=>$database->table('records')->where('id',99)->delete(),
    'forget-again'=>fn()=>$database->forgetRecordModificationState(),
    'ignore-existing'=>fn()=>$database->table('records')->insertOrIgnore(['id'=>1,'value'=>'ignored']),
    'returning-ignore'=>fn()=>$database->table('records')->insertOrIgnoreReturning(['id'=>1,'value'=>'ignored'],['*'],['id']),
    'insert-failure'=>fn()=>$database->table('records')->insert(['id'=>1,'value'=>'duplicate']),
    'forget-after-failure'=>fn()=>$database->forgetRecordModificationState(),
    'insert-using-empty'=>fn()=>$database->table('records')->insertUsing(['id','value'],$database->table('records')->select(['id','value'])->where('id',99)),
    'delete-hit'=>fn()=>$database->table('records')->where('id',1)->delete(),
    'forget-after-delete'=>fn()=>$database->forgetRecordModificationState(),
    'insert-id'=>fn()=>$database->table('records')->insertGetId(['value'=>'new']),
    'forget-before-returning'=>fn()=>$database->forgetRecordModificationState(),
    'returning-insert'=>fn()=>$database->table('records')->insertOrIgnoreReturning(['id'=>2,'value'=>'returned'],['*'],['id']),
    'upsert'=>fn()=>$database->table('records')->upsert([['id'=>1,'value'=>'upserted']],['id'],['value']),
    'reset'=>fn()=>$database->forgetRecordModificationState(),
]as$operation=>$action){
    $failed=false;try{$action();}catch(\Illuminate\Database\UniqueConstraintViolationException){if($operation!=='insert-failure')throw new \RuntimeException('Unexpected native mutation failure.');$failed=true;}
    $modifications[]=['operation'=>$operation,'modified'=>$database->hasModifiedRecords(),'failed'=>$failed,'rows'=>(int)$pdo->query('select count(*) from records')->fetchColumn()];
}
$durations=[];foreach([0,0.001,1,999,1000,1001,1500,61000,3661000,86400000,604800000,2419200000,29030400000]as$milliseconds)$durations[]=['milliseconds'=>$milliseconds,'text'=>$command->duration($milliseconds)];
preg_match_all('/public function (test\w+)\(/',file_get_contents($argv[1].'/WorkCommandTest.php'),$methods);
file_put_contents($argv[2],json_encode(['reference'=>'Ten observations execute the pinned production WorkCommand constructor, Symfony option binding, getQueue, runWorker and gatherWorkerOptions through a controlled worker boundary. Twenty production connection/query-builder observations use real SQLite to capture modification state across successful, empty, ignored and failed mutations, reads and explicit resets. Thirteen duration observations invoke the actual inherited human-runtime formatter with explicit start/end times. These observations do not emulate console output. The separate full-framework runner executes every original integration method unchanged with real Laravel, Testbench, PHPUnit and SQLite.','integrationRunner'=>'tools/test-native-framework.ps1 -Suite queue-work-command','integrationMethods'=>$methods[1],'cases'=>$cases,'modifications'=>$modifications,'durations'=>$durations],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
