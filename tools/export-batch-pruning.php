<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['batch-pruning']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class BatchPruningTrace { public static array $runs=[]; }
trait ObservesPruning {
    public function run(\Symfony\Component\Console\Input\InputInterface $input,\Symfony\Component\Console\Output\OutputInterface $output):int {
        $code=null;$failure=null;
        try { return$code=parent::run($input,$output); }
        catch(\Throwable $error) { $failure=$error->getMessage();throw$error; }
        finally {
            $text=null;if($output instanceof \Symfony\Component\Console\Output\BufferedOutput){$text=$output->fetch();$output->write($text,false,\Symfony\Component\Console\Output\OutputInterface::OUTPUT_RAW);}
            BatchPruningTrace::$runs[]=['hours'=>$input->getOption('hours'),'unfinished'=>$input->getOption('unfinished'),'cancelled'=>$input->getOption('cancelled'),'output'=>$text,'exitCode'=>$code,'error'=>$failure];
        }
    }
}
trait RecordsBatchPruning {
    use SqsExpectations;
    protected function pruneBoundary($method,\DateTimeInterface $before){RetryTrace::record($method,[$before->getTimestamp()]);return$this->boundary($method,[$before],fn()=>0);}
    public function prune(\DateTimeInterface $before){return$this->pruneBoundary('prune',$before);}
}
class DatabasePruningDouble extends \Illuminate\Bus\DatabaseBatchRepository {
    use RecordsBatchPruning;
    public function __construct() {}
    public function pruneUnfinished(\DateTimeInterface $before){return$this->pruneBoundary('pruneUnfinished',$before);}
    public function pruneCancelled(\DateTimeInterface $before){return$this->pruneBoundary('pruneCancelled',$before);}
}
class FinishedPruningDouble implements \Illuminate\Bus\PrunableBatchRepository {
    use RecordsBatchPruning;
    public function get($limit,$before){throw new \LogicException('Unexpected get.');}
    public function find(string $batchId){throw new \LogicException('Unexpected find.');}
    public function store(\Illuminate\Bus\PendingBatch $batch){throw new \LogicException('Unexpected store.');}
    public function incrementTotalJobs(string $batchId,int $amount){throw new \LogicException('Unexpected increment.');}
    public function decrementPendingJobs(string $batchId,string $jobId){throw new \LogicException('Unexpected decrement.');}
    public function incrementFailedJobs(string $batchId,string $jobId){throw new \LogicException('Unexpected failure.');}
    public function markAsFinished(string $batchId){throw new \LogicException('Unexpected finish.');}
    public function cancel(string $batchId){throw new \LogicException('Unexpected cancel.');}
    public function delete(string $batchId){throw new \LogicException('Unexpected delete.');}
    public function transaction(\Closure $callback){throw new \LogicException('Unexpected transaction.');}
    public function rollBack(){throw new \LogicException('Unexpected rollback.');}
}
SqsDoubles::$factories[\Illuminate\Bus\DatabaseBatchRepository::class]=fn()=>new DatabasePruningDouble;
SqsDoubles::$factories[\Illuminate\Bus\PrunableBatchRepository::class]=fn()=>new FinishedPruningDouble;
class ObservedBatchPruningCommand extends \Illuminate\Queue\Console\PruneBatchesCommand { use ObservesPruning; }
$source=file_get_contents($argv[1].'/PruneBatchesCommandTest.php');
$source=str_replace('use Illuminate\\Queue\\Console\\PruneBatchesCommand;','use LaravelDotnetReference\\ObservedBatchPruningCommand as PruneBatchesCommand;',$source);
$source=str_replace('use Illuminate\\Foundation\\Application;','use LaravelDotnetReference\\RetryReferenceApplication as Application;',$source);
eval(substr($source,5));
function resetBatchPruning(){BatchPruningTrace::$runs=[];RetryTrace::$calls=[];SqsDoubles::$created=[];\Illuminate\Support\Carbon::setTestNow('2026-01-01T00:00:00+00:00');}
$cases=[];$class=\Illuminate\Tests\Queue\PruneBatchesCommandTest::class;
foreach(get_class_methods($class)as$method){if(!str_starts_with($method,'test'))continue;resetBatchPruning();$test=new$class;$test->$method();SqsDoubles::verifyAll();$cases[]=['source'=>$method,'runs'=>BatchPruningTrace::$runs,'calls'=>RetryTrace::$calls];}
$policies=[];
foreach(['default','all-retentions','zero-options','finished-only','unsupported','clock-advances','error']as$name){
    resetBatchPruning();$app=new RetryReferenceApplication;$input=[];
    $repository=$name==='unsupported'?new \stdClass:SqsDoubles::for($name==='finished-only'?\Illuminate\Bus\PrunableBatchRepository::class:\Illuminate\Bus\DatabaseBatchRepository::class);
    if($name==='all-retentions')$input=['--hours'=>'12','--unfinished'=>'48','--cancelled'=>'72'];
    if(in_array($name,['zero-options','finished-only','unsupported','clock-advances','error']))$input=['--hours'=>'0','--unfinished'=>'0','--cancelled'=>'0'];
    if($name!=='unsupported'){
        $before=\Illuminate\Support\Carbon::now()->subHours($input['--hours']??24)->getTimestamp();
        $expect=$repository->expects('prune')->with(SqsArgument::satisfies(fn($date)=>$date->getTimestamp()===$before));
        if($name==='error')$expect->throws(new \RuntimeException('prune failed'));
        elseif($name==='clock-advances')$expect->resolves(function(){\Illuminate\Support\Carbon::setTestNow(\Illuminate\Support\Carbon::now()->addHour());return 5;});else$expect->returns(5);
        if(isset($input['--unfinished'])&&$repository instanceof DatabasePruningDouble){
            $unfinished=\Illuminate\Support\Carbon::now()->addHours($name==='clock-advances'?1:0)->subHours($input['--unfinished'])->getTimestamp();
            $expect=$repository->expects('pruneUnfinished')->with(SqsArgument::satisfies(fn($date)=>$date->getTimestamp()===$unfinished));
            if($name==='error')$expect->never();elseif($name==='clock-advances')$expect->resolves(function(){\Illuminate\Support\Carbon::setTestNow(\Illuminate\Support\Carbon::now()->addHour());return 3;});else$expect->returns(3);
            $cancelled=\Illuminate\Support\Carbon::now()->addHours($name==='clock-advances'?2:0)->subHours($input['--cancelled'])->getTimestamp();
            $expect=$repository->expects('pruneCancelled')->with(SqsArgument::satisfies(fn($date)=>$date->getTimestamp()===$cancelled));if($name==='error')$expect->never();else$expect->returns(2);
        }
    }
    $app->instance(\Illuminate\Bus\BatchRepository::class,$repository);$command=new ObservedBatchPruningCommand;$command->setLaravel($app);
    try{$command->run(new \Symfony\Component\Console\Input\ArrayInput($input),new \Symfony\Component\Console\Output\BufferedOutput);}
    catch(\RuntimeException $error){if($name!=='error'||$error->getMessage()!=='prune failed')throw$error;}
    SqsDoubles::verifyAll();$policies[]=['name'=>$name,'capability'=>$name==='unsupported'?'none':($name==='finished-only'?'finished':'database'),'runs'=>BatchPruningTrace::$runs,'calls'=>RetryTrace::$calls];
}
\Illuminate\Support\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['reference'=>'Both unchanged PruneBatchesCommandTest methods, including original received-call assertions, plus seven production command policy observations. Application bootstrap is bypassed; configured repository boundaries validate cutoff instants and call counts. Unconfigured original spy calls return zero and their NullOutput remains untouched.','cases'=>$cases,'policies'=>$policies],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
