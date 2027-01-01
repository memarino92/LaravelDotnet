<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['queue-exceptions']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
require $argv[1].'/QueueExceptionTest.php';
function queueExceptionObservation($value){
    if($value instanceof \Illuminate\Contracts\Queue\Job)return['jobName'=>$value->resolveName()];
    if(is_array($value))return array_map(queueExceptionObservation(...),$value);
    return$value;
}
$cases=[];$class=\Illuminate\Tests\Queue\QueueExceptionTest::class;
foreach(get_class_methods($class)as$method){
    if(!str_starts_with($method,'test'))continue;RetryTrace::$assertions=[];$test=new$class;$test->$method();
    $cases[]=['source'=>$method,'assertions'=>queueExceptionObservation(RetryTrace::$assertions)];
}
class NativeCustomMax extends \Illuminate\Queue\MaxAttemptsExceededException {}
class NativeCustomTimeout extends \Illuminate\Queue\TimeoutExceededException {}
class NativeOverwriteJob extends \Illuminate\Queue\MaxAttemptsExceededException {
    public function __construct($message){parent::__construct($message);$this->job=new \Illuminate\Tests\Queue\MyFakeRedisJob;}
}
$policies=[];
foreach(['max'=>\Illuminate\Queue\MaxAttemptsExceededException::class,'timeout'=>\Illuminate\Queue\TimeoutExceededException::class,'customMax'=>NativeCustomMax::class,'customTimeout'=>NativeCustomTimeout::class,'overwriteJob'=>NativeOverwriteJob::class]as$kind=>$type){
    $job=new \Illuminate\Tests\Queue\MyFakeRedisJob;$exception=$type::forJob($job);
    $policies[]=['kind'=>$kind,'class'=>class_basename($exception),'message'=>$exception->getMessage(),'sameJob'=>$exception->job===$job,
        'maxFamily'=>$exception instanceof \Illuminate\Queue\MaxAttemptsExceededException,'timeoutFamily'=>$exception instanceof \Illuminate\Queue\TimeoutExceededException];
}
file_put_contents($argv[2],json_encode(['reference'=>'Both original QueueExceptionTest methods run unchanged, exercising genuine Laravel factories and strict message/job-identity assertions. Job normalization happens only after those assertions pass. Five native production observations additionally record factory subtype preservation, timeout/max-attempts family relationships and restoration of the supplied job after a custom constructor replaces it. No backend Redis connection is created.','cases'=>$cases,'policies'=>$policies],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
