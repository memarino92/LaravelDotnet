<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['queue-commit-policy']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class CommitPolicyAssertions extends RetryAssertions {
    public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Original commit-policy false assertion failed.');RetryTrace::$assertions[]=['false',$actual];}
}
$source=file_get_contents($argv[1].'/BeforeCommitContractTest.php');
$source=str_replace('use PHPUnit\\Framework\\TestCase;','use LaravelDotnetReference\\CommitPolicyAssertions as TestCase;',$source);
eval(substr($source,5));
$cases=[];$class=\Illuminate\Tests\Queue\BeforeCommitContractTest::class;
foreach(get_class_methods($class)as$method){
    if(!str_starts_with($method,'test'))continue;RetryTrace::$assertions=[];$test=new$class;$test->$method();
    $cases[]=['source'=>$method,'assertions'=>RetryTrace::$assertions];
}
class NativeCommitPolicyQueue extends \Illuminate\Queue\SyncQueue {
    public function decision($job){return$this->shouldDispatchAfterCommit($job);}
}
class NativeCommitPolicyJob {public $afterCommit;}
class NativeCommitPolicyContractJob extends NativeCommitPolicyJob implements \Illuminate\Contracts\Queue\ShouldQueueAfterCommit {}
$policies=[];
$values=['unset'=>null,'null'=>null,'false'=>false,'true'=>true,'zero'=>0,'zeroString'=>'0','emptyString'=>'','emptyArray'=>[],'one'=>1,'text'=>'yes'];
foreach([false,true]as$global)foreach([false,true]as$contract)foreach($values as$tag=>$value){
    $job=$contract?new NativeCommitPolicyContractJob:new NativeCommitPolicyJob;
    if($tag==='unset')unset($job->afterCommit);else$job->afterCommit=$value;
    $native=(new NativeCommitPolicyQueue($global))->decision($job);
    $policies[]=['kind'=>'object','global'=>$global,'contract'=>$contract,'tag'=>$tag,'value'=>$value,'nativeValue'=>$native,'defer'=>(bool)$native];
}
foreach([false,true]as$global)foreach(['handler','closure']as$kind){
    $job=$kind==='handler'?'handler':static fn()=>null;$native=(new NativeCommitPolicyQueue($global))->decision($job);
    $policies[]=['kind'=>$kind,'global'=>$global,'nativeValue'=>$native,'defer'=>(bool)$native];
}
file_put_contents($argv[2],json_encode(['reference'=>'All five original BeforeCommitContractTest methods run unchanged with native traits and their strict assertions. An assertion-host import adapter records false assertions. Forty-four additional observations invoke the genuine production Queue::shouldDispatchAfterCommit through SyncQueue, preserving the native untyped return and its caller truthiness. The marker contract is overridden only by explicit false; other false-like values still defer. No CLR policy or transport behavior is inferred from these reference observations.','cases'=>$cases,'policies'=>$policies],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
