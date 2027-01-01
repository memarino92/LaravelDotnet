<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['beanstalkd-queue']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class BeanstalkTrace {public static array $calls=[];}
class BeanstalkClientDouble {
    use SqsExpectations;
    public function __call($method,$arguments){$result=$this->boundary($method,$arguments);BeanstalkTrace::$calls[]=['kind'=>$method,'arguments'=>$arguments,'result'=>$result];return$result;}
}
class BeanstalkIdDouble implements \Pheanstalk\Contract\JobIdInterface {
    use SqsExpectations;
    public string $observedId='';
    public function getId():string{$this->observedId=$this->boundary('getId',func_get_args())??'';BeanstalkTrace::$calls[]=['kind'=>'getId','arguments'=>[],'result'=>$this->observedId];return$this->observedId;}
}
SqsDoubles::$factories[\Pheanstalk\Contract\PheanstalkManagerInterface::class]=fn()=>new BeanstalkClientDouble;
SqsDoubles::$factories[\Pheanstalk\Contract\JobIdInterface::class]=fn()=>new BeanstalkIdDouble;
require $argv[1].'/QueueBeanstalkdQueueTest.php';require $argv[1].'/QueueBeanstalkdJobTest.php';
function beanstalkObservation($value){
    if($value instanceof \Illuminate\Queue\Jobs\BeanstalkdJob)return['raw'=>beanstalkObservation($value->getRawBody()),'id'=>$value->getJobId(),'queue'=>$value->getQueue(),'connection'=>$value->getConnectionName(),'deleted'=>$value->isDeleted(),'released'=>$value->isReleased(),'failed'=>$value->hasFailed()];
    if($value instanceof \Pheanstalk\Values\TubeName)return['tube'=>$value->value];
    if($value instanceof \Pheanstalk\Values\TubeList)return['tubes'=>array_map(beanstalkObservation(...),iterator_to_array($value))];
    if($value instanceof BeanstalkIdDouble)return['id'=>$value->observedId];
    if($value instanceof \Pheanstalk\Values\Job)return['id'=>$value->getId(),'body'=>beanstalkObservation($value->getData())];
    if($value instanceof \Pheanstalk\Contract\JobIdInterface)return['id'=>$value->getId()];
    if($value instanceof BeanstalkClientDouble)return['client'=>'pheanstalk'];
    if($value instanceof \Throwable)return['class'=>get_class($value),'message'=>$value->getMessage()];
    if(is_string($value)&&str_starts_with($value,'{')){try{return['payload'=>beanstalkObservation(json_decode($value,true,flags:JSON_THROW_ON_ERROR))];}catch(\JsonException){}}
    if(is_string($value)&&str_starts_with($value,'O:'))return['serializedState'=>beanstalkObservation((array)unserialize($value,['allowed_classes'=>false]))];
    if(is_array($value))return array_map(beanstalkObservation(...),$value);
    if(is_object($value))return['class'=>get_class($value),'properties'=>beanstalkObservation(get_object_vars($value))];
    return$value;
}
$cases=[];
foreach([\Illuminate\Tests\Queue\QueueBeanstalkdQueueTest::class,\Illuminate\Tests\Queue\QueueBeanstalkdJobTest::class]as$class)foreach(get_class_methods($class)as$method){
    if(!str_starts_with($method,'test'))continue;BeanstalkTrace::$calls=[];RetryTrace::$assertions=[];SqsDoubles::$created=[];
    \Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');\Illuminate\Support\Str::createUuidsUsing(fn()=>'00000000-0000-4000-8000-000000000001');
    try{$test=new$class;$test->$method();SqsDoubles::verifyAll();$cases[]=['source'=>$method,'calls'=>beanstalkObservation(BeanstalkTrace::$calls),'assertions'=>beanstalkObservation(RetryTrace::$assertions)];}
    finally{\Illuminate\Support\Carbon::setTestNow();\Illuminate\Support\Str::createUuidsNormally();}
}
$policies=[];
$client=new BeanstalkClientDouble;
$queue=new \Illuminate\Queue\BeanstalkdQueue($client,'default',60);
$stats=new \Pheanstalk\Values\TubeStats(new \Pheanstalk\Values\TubeName('emails'),1,3,2,5,9,20,1,0,1,0,0,0,0);
$client->expects('statsTube')->with(SqsArgument::satisfies(fn($tube)=>$tube instanceof \Pheanstalk\Values\TubeName&&$tube->value==='emails'))->returns($stats)->times(4);
BeanstalkTrace::$calls=[];
$metrics=[$queue->size('emails'),$queue->pendingSize('emails'),$queue->delayedSize('emails'),$queue->reservedSize('emails')];
if($metrics!==[10,3,5,2])throw new \RuntimeException('Native metrics no longer exclude buried jobs.');
$client->verify();$policies[]=['source'=>'nativeTubeStatistics','metrics'=>$metrics,'calls'=>beanstalkObservation(BeanstalkTrace::$calls)];
BeanstalkTrace::$calls=[];
$unsupported=['totals'=>[$queue->totalSize(),$queue->totalPendingSize(),$queue->totalDelayedSize(),$queue->totalReservedSize()],
    'browsing'=>[$queue->pendingJobs()->all(),$queue->delayedJobs()->all(),$queue->reservedJobs()->all(),$queue->allPendingJobs()->all(),$queue->allDelayedJobs()->all(),$queue->allReservedJobs()->all()],
    'oldest'=>$queue->creationTimeOfOldestPendingJob(),'clearable'=>$queue instanceof \Illuminate\Contracts\Queue\ClearableQueue];
$policies[]=['source'=>'nativeUnsupportedInspection','result'=>$unsupported,'calls'=>BeanstalkTrace::$calls];
BeanstalkTrace::$calls=[];
$default=new \Pheanstalk\Values\TubeName('default');$selected=new \Pheanstalk\Values\TubeName('emails');$other=new \Pheanstalk\Values\TubeName('other');
$client->expects('watch')->with(SqsArgument::satisfies(fn($tube)=>$tube instanceof \Pheanstalk\Values\TubeName&&$tube->value==='emails'));
$client->expects('listTubesWatched')->with(SqsArgument::none())->returns(new \Pheanstalk\Values\TubeList($default,$selected,$other));
$client->expects('ignore')->with($default);$client->expects('ignore')->with($other);
$client->expects('reserveWithTimeout')->with(0)->returns(null);
$result=$queue->pop('emails');$client->verify();
$policies[]=['source'=>'nativeWatchReplacementAndEmptyReserve','result'=>$result,'calls'=>beanstalkObservation(BeanstalkTrace::$calls)];
foreach([0,1,4]as$reserves){
    BeanstalkTrace::$calls=[];$client=new BeanstalkClientDouble;
    $id=new \Pheanstalk\Values\JobId('18446744073709551615');$message=new \Pheanstalk\Values\Job($id,'{"job":"handler","data":null}');
    $stats=new \Pheanstalk\Values\JobStats($id,$selected,\Pheanstalk\Values\JobState::RESERVED,1024,0,0,60,60,0,$reserves,0,0,0,0);
    $client->expects('statsJob')->with($message)->returns($stats);
    $job=new \Illuminate\Queue\Jobs\BeanstalkdJob(new \Illuminate\Container\Container,$client,$message,'beanstalkd','emails');
    $attempts=$job->attempts();if($attempts!==$reserves)throw new \RuntimeException('Native attempts differ from reserves.');$client->verify();
    $policies[]=['source'=>'nativeReservationAttempts','reserves'=>$reserves,'attempts'=>$attempts,'job'=>beanstalkObservation($job),'calls'=>beanstalkObservation(BeanstalkTrace::$calls)];
}
file_put_contents($argv[2],json_encode(['reference'=>'All six original QueueBeanstalkdQueueTest and five QueueBeanstalkdJobTest methods execute unchanged with real production queue/job and Pheanstalk 8.0.2 value classes. Strict configured client boundaries validate argument values/types and call counts. The typed job-ID double uses the original mock string-default behavior when no result is configured. Clock/UUID are fixed before originals; inert serialized state normalizes only after original assertions pass. Additional native production observations retain actual typed statistics.','cases'=>$cases,'policies'=>$policies],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
