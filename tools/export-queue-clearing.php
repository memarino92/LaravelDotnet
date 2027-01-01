<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['queue-clearing']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class ClearingTrace {public static array $runs=[];public static $queue=null;}
class ClearingManagerDouble extends RetryManagerDouble {
    public function connection($name=null){return ClearingTrace::$queue=parent::connection($name);}
}
SqsDoubles::$factories[\Illuminate\Queue\QueueManager::class]=fn()=>new ClearingManagerDouble;
class ClearingConfigDouble extends \Illuminate\Config\Repository {
    use SqsExpectations;
    public function offsetGet($key):mixed{return$this->boundary('offsetGet',func_get_args());}
    public function get($key,$default=null){return$this->boundary('get',func_get_args());}
}
SqsDoubles::$factories[\Illuminate\Contracts\Config\Repository::class]=fn()=>new ClearingConfigDouble;
class ObservedClearingCommand extends \Illuminate\Queue\Console\ClearCommand {
    public function run(\Symfony\Component\Console\Input\InputInterface $input,\Symfony\Component\Console\Output\OutputInterface $output):int {
        $code=null;$error=null;
        try{return$code=parent::run($input,$output);}
        catch(\Throwable $failure){$error=$failure->getMessage();throw$failure;}
        finally{
            $text=$output->fetch();$output->write($text,false,\Symfony\Component\Console\Output\OutputInterface::OUTPUT_RAW);
            ClearingTrace::$runs[]=['connection'=>$input->getArgument('connection'),'queue'=>$input->getOption('queue'),'force'=>$input->getOption('force'),'output'=>$text,'exitCode'=>$code,'error'=>$error];
        }
    }
}
$source=file_get_contents($argv[1].'/QueueClearCommandTest.php');
$source=str_replace('use Illuminate\\Foundation\\Application;','use LaravelDotnetReference\\RetryReferenceApplication as Application;',$source);
$source=str_replace('use Illuminate\\Queue\\Console\\ClearCommand;','use LaravelDotnetReference\\ObservedClearingCommand as ClearCommand;',$source);
eval(substr($source,5));
function resetClearing(){ClearingTrace::$runs=[];ClearingTrace::$queue=null;RetryTrace::$calls=[];RetryTrace::$assertions=[];SqsDoubles::$created=[];ObservedClearingCommand::prohibit(false);}
$cases=[];
foreach(get_class_methods(\Illuminate\Tests\Queue\QueueClearCommandTest::class)as$method){
    if(!str_starts_with($method,'test'))continue;resetClearing();$test=new \Illuminate\Tests\Queue\QueueClearCommandTest;$test->$method();SqsDoubles::verifyAll();
    $cases[]=['source'=>$method,'counts'=>(new \ReflectionProperty(ClearingTrace::$queue,'counts'))->getValue(ClearingTrace::$queue),'cleared'=>ClearingTrace::$queue->cleared,'defaultQueue'=>'default','runs'=>ClearingTrace::$runs,'calls'=>RetryTrace::$calls,'assertions'=>RetryTrace::$assertions];
}
class ClearingQueue extends \Illuminate\Tests\Queue\FakeClearableQueue {
    public array $calls=[];
    public function clear($queue){$this->calls[]=$queue;if($queue==='explode')throw new \RuntimeException('clear failed');return parent::clear($queue);}
}
$policies=[];
foreach(['zero-option','zero-item','numeric-duplicates','empty-list','singular','configured-default','explicit-connection','unsupported','prohibited','failure']as$name){
    resetClearing();$app=new RetryReferenceApplication;$app['env']='testing';$input=[];$counts=['high'=>3,'low'=>0,'default'=>2,'emails'=>1,'1'=>2,'01'=>7];$defaultQueue=$name==='configured-default'?'emails':'default';
    $queue=new ClearingQueue($counts);$connection='redis';
    if($name==='zero-option')$input['--queue']='0';
    elseif($name==='zero-item')$input['--queue']='high,0,low';
    elseif($name==='numeric-duplicates')$input['--queue']='1,01,1e0';
    elseif($name==='empty-list')$input['--queue']=' , , ';
    elseif($name==='singular')$input['--queue']='emails';
    elseif($name==='explicit-connection'){$input['connection']='custom';$connection='custom';}
    elseif($name==='unsupported')$queue=new \Illuminate\Queue\NullQueue;
    elseif($name==='prohibited')ObservedClearingCommand::prohibit();
    elseif($name==='failure')$input['--queue']='high,explode,low';
    $app['config']=new \Illuminate\Config\Repository(['queue'=>['default'=>'redis','connections'=>[$connection=>['queue'=>$defaultQueue]]]]);
    $manager=SqsDoubles::for(\Illuminate\Queue\QueueManager::class);
    if($name!=='prohibited')$manager->expects('connection')->with($connection)->returns($queue);
    $app['queue']=$manager;$command=new ObservedClearingCommand;$command->setLaravel($app);
    try{$command->run(new \Symfony\Component\Console\Input\ArrayInput($input),new \Symfony\Component\Console\Output\BufferedOutput);}catch(\RuntimeException $error){if($name!=='failure')throw$error;}
    SqsDoubles::verifyAll();$policies[]=['name'=>$name,'counts'=>$counts,'defaultQueue'=>$defaultQueue,'cleared'=>$queue instanceof ClearingQueue?$queue->calls:[],'runs'=>ClearingTrace::$runs,'calls'=>RetryTrace::$calls];
}
ObservedClearingCommand::prohibit(false);
file_put_contents($argv[2],json_encode(['reference'=>'All five original QueueClearCommandTest methods unchanged except application/command import adapters; strict config/manager boundaries and original assertions execute. Ten supplemental production policies cover truthiness, numeric uniqueness, defaults, unsupported/prohibited execution and partial failure.','cases'=>$cases,'policies'=>$policies],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
