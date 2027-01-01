<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['redis-queue']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class RedisTrace {public static array $calls=[];}
trait RedisConnectionBoundary {
    use SqsExpectations;
    public function __construct(){}
    public function passthru(){return$this;}
    public function isCluster(){RedisTrace::$calls[]=['kind'=>'isCluster'];return$this->boundary('isCluster',func_get_args());}
    public function command($method,array $parameters=[]){RedisTrace::$calls[]=['kind'=>'command','method'=>$method,'arguments'=>$parameters];return$this->boundary('command',func_get_args());}
    public function client(){return$this->boundary('client',func_get_args());}
    public function scan($cursor=null,$options=[]){RedisTrace::$calls[]=['kind'=>'scan','cursor'=>$cursor,'options'=>$options];return$this->boundary('scan',func_get_args());}
}
class RedisConnectionDouble extends \Illuminate\Redis\Connections\Connection {
    use RedisConnectionBoundary;
    public function createSubscription($channels,\Closure $callback,$method='subscribe'){throw new \RuntimeException('Unexpected subscription boundary.');}
}
class PhpRedisConnectionDouble extends \Illuminate\Redis\Connections\PhpRedisConnection {use RedisConnectionBoundary;}
class PhpRedisClusterDouble extends \Illuminate\Redis\Connections\PhpRedisClusterConnection {use RedisConnectionBoundary;}
class PredisClusterDouble extends \Illuminate\Redis\Connections\PredisClusterConnection {use RedisConnectionBoundary;}
class RedisFactoryDouble implements \Illuminate\Contracts\Redis\Factory {
    use SqsExpectations;
    public function connection($name=null){RedisTrace::$calls[]=['kind'=>'connection','arguments'=>func_get_args()];return$this->boundary('connection',func_get_args());}
}
class RedisQueueBoundary extends \Illuminate\Queue\RedisQueue {
    use SqsExpectations;
    public function __construct(){}
    public function deleteReserved($queue,$job){RedisTrace::$calls[]=['kind'=>'deleteReserved','arguments'=>func_get_args()];return$this->boundary('deleteReserved',func_get_args());}
    public function deleteAndRelease($queue,$job,$delay){RedisTrace::$calls[]=['kind'=>'deleteAndRelease','arguments'=>func_get_args()];return$this->boundary('deleteAndRelease',func_get_args());}
}
foreach([
    \Illuminate\Contracts\Redis\Factory::class=>RedisFactoryDouble::class,
    \Illuminate\Redis\Connections\Connection::class=>RedisConnectionDouble::class,
    \Illuminate\Redis\Connections\PhpRedisConnection::class=>PhpRedisConnectionDouble::class,
    \Illuminate\Redis\Connections\PhpRedisClusterConnection::class=>PhpRedisClusterDouble::class,
    \Illuminate\Redis\Connections\PredisClusterConnection::class=>PredisClusterDouble::class,
    \Illuminate\Queue\RedisQueue::class=>RedisQueueBoundary::class,
]as$type=>$boundary)SqsDoubles::$factories[$type]=fn()=>new $boundary;
require $argv[1].'/QueueRedisQueueTest.php';require $argv[1].'/QueueRedisJobTest.php';
function redisObservation($value){
    if($value instanceof \Illuminate\Queue\Jobs\RedisJob)return ['raw'=>$value->getRawBody(),'reserved'=>$value->getReservedJob(),'attempts'=>$value->attempts(),'id'=>$value->getJobId(),'queue'=>$value->getQueue(),'connection'=>$value->getConnectionName(),'deleted'=>$value->isDeleted(),'released'=>$value->isReleased()];
    if(is_array($value))return array_map(redisObservation(...),$value);
    if(is_object($value))return ['class'=>get_class($value)];
    return$value;
}
$cases=[];$remaining=[];
foreach([\Illuminate\Tests\Queue\QueueRedisQueueTest::class,\Illuminate\Tests\Queue\QueueRedisJobTest::class]as$class)foreach(get_class_methods($class)as$method){
    if(!str_starts_with($method,'test'))continue;
    $reflection=new \ReflectionMethod($class,$method);$required=$reflection->getAttributes(\PHPUnit\Framework\Attributes\RequiresPhpExtension::class);
    if($required&&!extension_loaded($required[0]->getArguments()[0])){$remaining[]=['source'=>$method,'reason'=>'Requires the real '.$required[0]->getArguments()[0].' PHP extension; no replacement Redis class/constants are fabricated.'];continue;}
    RedisTrace::$calls=[];RetryTrace::$assertions=[];SqsDoubles::$created=[];
    $test=new$class;$test->$method();SqsDoubles::verifyAll();
    $cases[]=['source'=>$method,'calls'=>redisObservation(RedisTrace::$calls),'assertions'=>redisObservation(RetryTrace::$assertions)];
}
$jobPolicies=[];
foreach([['attempts'=>0,'id'=>'example'],['attempts'=>4,'id'=>null],[],['attempts'=>null]]as$payload){
    $raw=json_encode($payload,JSON_THROW_ON_ERROR);$reserved=json_encode(['attempts'=>($payload['attempts']??0)+1,'id'=>$payload['id']??null],JSON_THROW_ON_ERROR);
    $job=new \Illuminate\Queue\Jobs\RedisJob(new \Illuminate\Container\Container,new RedisQueueBoundary,$raw,$reserved,'redis','emails');
    $jobPolicies[]=['input'=>$payload,'job'=>redisObservation($job)];
}
preg_match_all('/^    public function (test\w+)\(/m',file_get_contents($argv[1].'/RedisQueueTest.php'),$integration);
file_put_contents($argv[2],json_encode(['reference'=>'Original Redis queue key/cluster discovery and Redis job unit methods execute unchanged with strict configured service boundaries; the real extension-gated scan case remains explicit when unavailable. Native job metadata policies supplement the originals. Real Redis integration methods are inventoried as pending, not replaced by an in-memory simulation.','cases'=>$cases,'remainingMethods'=>$remaining,'jobs'=>$jobPolicies,'remainingIntegrationMethods'=>$integration[1]],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
