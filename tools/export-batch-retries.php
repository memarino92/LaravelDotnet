<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['batch-retries']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class BatchRetryTrace { public static array $calls=[],$runs=[],$childCodes=[];public static ?\Throwable $childError=null; }
class BatchRetryRepositoryDouble extends \Illuminate\Bus\DatabaseBatchRepository {
    use SqsExpectations;
    public function __construct() {}
    public function find(string $batchId) { $result=$this->boundary('find',func_get_args());BatchRetryTrace::$calls[]=['find',$batchId,$result?->failedJobIds];return$result; }
}
class BatchRetryMutexDouble implements \Illuminate\Console\CommandMutex {
    use SqsExpectations;
    public function create($command) { BatchRetryTrace::$calls[]=['create',$command->isolatableId()];return$this->boundary('create',func_get_args()); }
    public function exists($command) { return$this->boundary('exists',func_get_args()); }
    public function forget($command) { BatchRetryTrace::$calls[]=['forget',$command->isolatableId()];return$this->boundary('forget',func_get_args()); }
}
SqsDoubles::$factories[\Illuminate\Bus\BatchRepository::class]=fn()=>new BatchRetryRepositoryDouble;
SqsDoubles::$factories[\Illuminate\Console\CommandMutex::class]=fn()=>new BatchRetryMutexDouble;
class ObservedBatchRetryCommand extends \Illuminate\Queue\Console\RetryBatchCommand {
    public function callSilent($command,array $arguments=[]) {
        BatchRetryTrace::$calls[]=['child',$command,$arguments];
        if(BatchRetryTrace::$childError)throw BatchRetryTrace::$childError;
        return BatchRetryTrace::$childCodes[$arguments['id']]??0;
    }
    public function run(\Symfony\Component\Console\Input\InputInterface $input,\Symfony\Component\Console\Output\OutputInterface $output):int {
        $failure=null;$code=null;
        try { return $code=parent::run($input,$output); }
        catch(\Throwable $error) { $failure=$error->getMessage();throw$error; }
        finally {
            $text=$output->fetch();$output->write($text,false,\Symfony\Component\Console\Output\OutputInterface::OUTPUT_RAW);
            $text=preg_replace('/\b[0-9]+(?:\.[0-9]+)?(?:ms|s)\b/','<duration>',$text);$text=preg_replace('/\.{3,}(?= <duration>)/','...',$text);
            BatchRetryTrace::$runs[]=['ids'=>$input->getArgument('id'),'isolated'=>$input->getOption('isolated'),'output'=>$text,'exitCode'=>$code,'error'=>$failure];
        }
    }
}
$source=file_get_contents($argv[1].'/RetryBatchCommandTest.php');
$source=str_replace('use Illuminate\\Queue\\Console\\RetryBatchCommand;','use LaravelDotnetReference\\ObservedBatchRetryCommand as RetryBatchCommand;',$source);
$source=str_replace('use Illuminate\\Foundation\\Application;','use LaravelDotnetReference\\RetryReferenceApplication as Application;',$source);
eval(substr($source,5));
function resetBatchRetry() { BatchRetryTrace::$calls=[];BatchRetryTrace::$runs=[];BatchRetryTrace::$childCodes=[];BatchRetryTrace::$childError=null;RetryTrace::$assertions=[];SqsDoubles::$created=[]; }
$cases=[];$class=\Illuminate\Tests\Queue\RetryBatchCommandTest::class;
foreach(get_class_methods($class)as$method) {
    if(!str_starts_with($method,'test'))continue;resetBatchRetry();$test=new$class;$test->$method();SqsDoubles::verifyAll();
    $cases[]=['source'=>$method,'runs'=>BatchRetryTrace::$runs,'calls'=>BatchRetryTrace::$calls,'assertions'=>RetryTrace::$assertions];
}
$policies=[];
foreach(['success','child-failure','mixed-batches','contended','contended-exit','child-error','empty-selection']as$name) {
    resetBatchRetry();$app=new RetryReferenceApplication;$repository=SqsDoubles::for(\Illuminate\Bus\BatchRepository::class);$app->instance(\Illuminate\Bus\BatchRepository::class,$repository);
    $input=['id'=>$name==='empty-selection'?[]:($name==='mixed-batches'?['missing','batch','batch','','0']:['batch'])];
    if($name==='mixed-batches')$repository->expects('find')->with('missing')->returns(null);
    if(!in_array($name,['contended','contended-exit','empty-selection']))$repository->expects('find')->with('batch')->returns((object)['failedJobIds'=>['job-1','job-2']]);
    if(in_array($name,['contended','contended-exit','child-error'])) {
        $input['--isolated']=$name==='contended-exit'?'12':true;
        $mutex=SqsDoubles::for(\Illuminate\Console\CommandMutex::class);$app->instance(\Illuminate\Console\CommandMutex::class,$mutex);
        $mutex->expects('create')->returns($name==='child-error');
        if($name==='child-error')$mutex->expects('forget')->returns(true);else{$mutex->expects('forget')->never();$repository->expects('find')->never();}
    }
    if($name==='child-failure')BatchRetryTrace::$childCodes['job-1']=1;
    if($name==='child-error')BatchRetryTrace::$childError=new \RuntimeException('child retry failed');
    $command=new ObservedBatchRetryCommand;$command->setLaravel($app);
    try { $command->run(new \Symfony\Component\Console\Input\ArrayInput($input),new \Symfony\Component\Console\Output\BufferedOutput); }
    catch(\RuntimeException $error) { if($name!=='child-error'||$error->getMessage()!=='child retry failed')throw$error; }
    SqsDoubles::verifyAll();$policies[]=['name'=>$name,'runs'=>BatchRetryTrace::$runs,'calls'=>BatchRetryTrace::$calls];
}
file_put_contents($argv[2],json_encode(['reference'=>'All three unchanged RetryBatchCommandTest methods plus seven native command policy observations. Application constructor bypasses bootstrap; only child command invocation is an explicit configured boundary. Original assertions and strict repository/mutex expectations execute before duration/padding normalization.','cases'=>$cases,'policies'=>$policies],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
