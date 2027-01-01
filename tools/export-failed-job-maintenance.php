<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['failed-job-maintenance']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class MaintenanceTrace { public static array $runs=[]; }
class MaintenanceProviderDouble extends RetryProviderDouble {
    public function instance() { return$this; }
    public function flush($hours=null,$queue=null) { RetryTrace::record('flush',func_get_args());return$this->boundary('flush',func_get_args()); }
}
class MaintenancePrunableDouble extends MaintenanceProviderDouble implements \Illuminate\Queue\Failed\PrunableFailedJobProvider {
    public function prune(\DateTimeInterface $before) { RetryTrace::record('prune',[$before->getTimestamp()]);return$this->boundary('prune',func_get_args()); }
}
SqsDoubles::$factories[\Illuminate\Queue\Failed\FailedJobProviderInterface::class]=fn()=>new MaintenanceProviderDouble;
SqsDoubles::$factories[\Illuminate\Queue\Failed\PrunableFailedJobProvider::class]=fn()=>new MaintenancePrunableDouble;
trait ObservesMaintenance {
    public function run(\Symfony\Component\Console\Input\InputInterface $input,\Symfony\Component\Console\Output\OutputInterface $output):int {
        $code=null;$failure=null;
        try { return$code=parent::run($input,$output); }
        catch(\Throwable $error) { $failure=$error->getMessage();throw$error; }
        finally {
            $text=$output->fetch();$output->write($text,false,\Symfony\Component\Console\Output\OutputInterface::OUTPUT_RAW);
            MaintenanceTrace::$runs[]=['command'=>$this->getName(),'ids'=>$this->getDefinition()->hasArgument('id')?$input->getArgument('id'):null,
                'hours'=>$this->getDefinition()->hasOption('hours')?$input->getOption('hours'):null,'queue'=>$this->getDefinition()->hasOption('queue')?$input->getOption('queue'):null,
                'prohibited'=>property_exists($this,'prohibitedFromRunning')?static::$prohibitedFromRunning:false,'output'=>$text,'exitCode'=>$code,'error'=>$failure];
        }
    }
}
class ObservedForgetCommand extends \Illuminate\Queue\Console\ForgetFailedCommand { use ObservesMaintenance; }
class ObservedFlushCommand extends \Illuminate\Queue\Console\FlushFailedCommand { use ObservesMaintenance; }
class ObservedPruneCommand extends \Illuminate\Queue\Console\PruneFailedJobsCommand { use ObservesMaintenance; }
$source=file_get_contents($argv[1].'/QueueForgetFailedCommandTest.php');
$source=str_replace('use Illuminate\\Queue\\Console\\ForgetFailedCommand;','use LaravelDotnetReference\\ObservedForgetCommand as ForgetFailedCommand;',$source);
$source=str_replace('use Illuminate\\Foundation\\Application;','use LaravelDotnetReference\\RetryReferenceApplication as Application;',$source);
eval(substr($source,5));
function resetMaintenance() { MaintenanceTrace::$runs=[];RetryTrace::$calls=[];RetryTrace::$assertions=[];SqsDoubles::$created=[];ObservedFlushCommand::prohibit(false); }
$cases=[];$class=\Illuminate\Tests\Queue\QueueForgetFailedCommandTest::class;
foreach(get_class_methods($class)as$method) {
    if(!str_starts_with($method,'test'))continue;resetMaintenance();$test=new$class;$test->$method();SqsDoubles::verifyAll();
    $cases[]=['source'=>$method,'runs'=>MaintenanceTrace::$runs,'calls'=>RetryTrace::$calls,'assertions'=>RetryTrace::$assertions];
}
$policies=[];
foreach(['forget-duplicates','forget-error','flush-all','flush-hours','flush-queue','flush-hours-queue','flush-zero','flush-prohibited','prune-default','prune-zero','prune-unsupported']as$name) {
    resetMaintenance();\Illuminate\Support\Carbon::setTestNow('2026-01-01T00:00:00+00:00');$app=new RetryReferenceApplication;$input=[];
    if(str_starts_with($name,'forget')) {
        $failer=SqsDoubles::for(\Illuminate\Queue\Failed\FailedJobProviderInterface::class);$command=new ObservedForgetCommand;
        if($name==='forget-duplicates') {
            $input=['id'=>['5','5','7']];$failer->expects('forget')->with('5')->returns(true);$failer->expects('forget')->with('5')->returns(false);$failer->expects('forget')->with('7')->returns(true);
        } else { $input=['id'=>['5','7']];$failer->expects('forget')->with('5')->throws(new \RuntimeException('forget failed'));$failer->expects('forget')->with('7')->never(); }
    } elseif(str_starts_with($name,'flush')) {
        $failer=SqsDoubles::for(\Illuminate\Queue\Failed\FailedJobProviderInterface::class);$command=new ObservedFlushCommand;
        if(in_array($name,['flush-hours','flush-hours-queue']))$input['--hours']='24';
        if(in_array($name,['flush-queue','flush-hours-queue']))$input['--queue']='emails';
        if($name==='flush-zero')$input=['--hours'=>'0','--queue'=>'0'];
        if($name==='flush-prohibited') { ObservedFlushCommand::prohibit();$failer->expects('flush')->never(); }
        else$failer->expects('flush')->with($input['--hours']??null,$input['--queue']??null);
    } else {
        $command=new ObservedPruneCommand;
        if($name==='prune-unsupported')$failer=new \Illuminate\Queue\Failed\NullFailedJobProvider;
        else {
            $failer=SqsDoubles::for(\Illuminate\Queue\Failed\PrunableFailedJobProvider::class);
            if($name==='prune-zero')$input=['--hours'=>'0'];
            $before=\Illuminate\Support\Carbon::now()->subHours($name==='prune-zero'?0:24)->getTimestamp();
            $failer->expects('prune')->with(SqsArgument::satisfies(fn($value)=>$value instanceof \DateTimeInterface&&$value->getTimestamp()===$before))->returns(3);
        }
    }
    $app->instance('queue.failer',$failer);$command->setLaravel($app);
    try { $command->run(new \Symfony\Component\Console\Input\ArrayInput($input),new \Symfony\Component\Console\Output\BufferedOutput); }
    catch(\RuntimeException $error) { if($name!=='forget-error'||$error->getMessage()!=='forget failed')throw$error; }
    SqsDoubles::verifyAll();$policies[]=['name'=>$name,'runs'=>MaintenanceTrace::$runs,'calls'=>RetryTrace::$calls];
}
ObservedFlushCommand::prohibit(false);\Illuminate\Support\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['reference'=>'All four unchanged QueueForgetFailedCommandTest methods plus native forget/flush/prune policy observations. Application constructor bypasses bootstrap; command run observation preserves original output, assertions and strict configured provider boundaries.','cases'=>$cases,'policies'=>$policies],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
