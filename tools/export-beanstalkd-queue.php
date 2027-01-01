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
file_put_contents($argv[2],json_encode(['reference'=>'All six original QueueBeanstalkdQueueTest and five QueueBeanstalkdJobTest methods execute unchanged with real production queue/job and Pheanstalk 8.0.2 value classes. Strict configured client boundaries validate argument values/types and call counts. The typed job-ID double uses the original mock string-default behavior when no result is configured. Clock/UUID are fixed before originals; inert serialized state normalizes only after original assertions pass.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
