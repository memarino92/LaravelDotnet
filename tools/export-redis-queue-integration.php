<?php
namespace LaravelDotnetReference;
$redisIntegrationReplay=true;require __DIR__.'/export-redis-queue.php';
foreach($manifest['fixtures']['redis-queue-integration']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
if(phpversion('redis')!=='6.2.0')throw new \RuntimeException('Pinned real PhpRedis 6.2.0 is required.');
if(!getenv('REDIS_PORT'))throw new \RuntimeException('Use the owned Redis server harness and set REDIS_PORT.');
require $argv[1].'/InteractsWithRedis.php';
class RedisIntegrationHost extends RetryAssertions {
    public $app;private array $after=[],$before=[];
    public function afterApplicationCreated($callback){$this->after[]=$callback;}
    public function beforeApplicationDestroyed($callback){$this->before[]=$callback;}
    protected function setUp():void{$this->app=new RetryReferenceApplication;$this->app['config']=new \Illuminate\Config\Repository(['queue'=>['connections'=>['redis'=>['queue'=>'default']]]]);foreach($this->after as$callback)$callback();}
    protected function tearDown():void{foreach(array_reverse($this->before)as$callback)$callback();}
    public function markTestSkipped($reason){throw new \RuntimeException('Unexpected native skip: '.$reason);}
    public function assertEquals($expected,$actual,...$messages){if($expected!=$actual)throw new \RuntimeException('Original equality assertion failed.');RetryTrace::$assertions[]=['equals',$actual];}
    public function assertNull($value,...$messages){if($value!==null)throw new \RuntimeException('Original null assertion failed.');RetryTrace::$assertions[]=['null'];}
    public function assertNotNull($value,...$messages){if($value===null)throw new \RuntimeException('Original nonnull assertion failed.');RetryTrace::$assertions[]=['notNull'];}
    public function assertInstanceOf($type,$value,...$messages){if(!$value instanceof $type)throw new \RuntimeException('Original instance assertion failed.');RetryTrace::$assertions[]=['instance',class_basename($value)];}
    public function assertIsString($value,...$messages){if(!is_string($value))throw new \RuntimeException('Original string assertion failed.');RetryTrace::$assertions[]=['string'];}
    public function assertContains($needle,$haystack,...$messages){if(!in_array($needle,(array)$haystack))throw new \RuntimeException('Original contains assertion failed.');RetryTrace::$assertions[]=['contains',$needle];}
    public function assertObjectHasProperty($name,$value,...$messages){if(!property_exists($value,$name))throw new \RuntimeException('Original property assertion failed.');RetryTrace::$assertions[]=['property',$name];}
    public function assertLessThanOrEqual($expected,$actual,...$messages){if($actual>$expected)throw new \RuntimeException('Original less/equal assertion failed.');RetryTrace::$assertions[]=['lessOrEqual',$expected,$actual];}
    public function assertGreaterThanOrEqual($expected,$actual,...$messages){if($actual<$expected)throw new \RuntimeException('Original greater/equal assertion failed.');RetryTrace::$assertions[]=['greaterOrEqual',$expected,$actual];}
}
class_alias(RedisIntegrationHost::class,'Orchestra\\Testbench\\TestCase');require $argv[1].'/RedisQueueTest.php';
function integrationValue($value,$key=null){
    if($key==='id'||$key==='uuid')return$value===null?null:'<generated-id>';
    if(is_string($value)&&strlen($value)===32&&ctype_alnum($value))return'<generated-id>';
    if(is_string($value)&&str_starts_with($value,'{')){try{return['payload'=>integrationValue(json_decode($value,true,flags:JSON_THROW_ON_ERROR))];}catch(\JsonException){}}
    if(is_string($value)&&str_starts_with($value,'O:'))return['serializedState'=>integrationValue((array)unserialize($value,['allowed_classes'=>false]))];
    if(is_array($value)){foreach($value as$name=>&$item)$item=integrationValue($item,$name);return$value;}
    if(is_object($value))return['class'=>get_class($value),'properties'=>integrationValue(get_object_vars($value))];
    return$value;
}
function integrationAssertions($assertions,$source){
    $assertions=integrationValue($assertions);
    if($source==='testNotExpireJobsWhenExpireNull'){
        $first=array_search('contains',array_column($assertions,0),true)-1;
        $blocks=array_chunk(array_slice($assertions,$first),4);
        foreach($blocks as$block)if(array_column($block,0)!==['instance','contains','lessOrEqual','greaterOrEqual'])throw new \RuntimeException('Unordered membership observation shape changed.');
        usort($blocks,fn($a,$b)=>strcmp(json_encode($a),json_encode($b)));
        $assertions=[...array_slice($assertions,0,$first),...array_merge(...$blocks)];
    }
    $result=[];$members=[];
    $flush=function()use(&$result,&$members){usort($members,fn($a,$b)=>strcmp(json_encode($a),json_encode($b)));array_push($result,...$members);$members=[];};
    foreach($assertions as$assertion){if($assertion[0]==='contains')$members[]=$assertion;else{$flush();$result[]=$assertion;}}
    $flush();return$result;
}
$cases=[];$remaining=[];$class=\Illuminate\Tests\Integration\Queue\RedisQueueTest::class;
foreach(get_class_methods($class)as$method){
    if(!str_starts_with($method,'test'))continue;$reflection=new \ReflectionMethod($class,$method);$requirements=$reflection->getAttributes(\PHPUnit\Framework\Attributes\RequiresPhpExtension::class);
    foreach($requirements as$required)if(!extension_loaded($required->getArguments()[0])){$remaining[]=['source'=>$method,'reason'=>'Requires real '.$required->getArguments()[0].' process support.'];continue 2;}
    $provider=$reflection->getAttributes(\PHPUnit\Framework\Attributes\DataProvider::class);$vectors=$provider?$class::{$provider[0]->getArguments()[0]}():[[]];
    foreach($vectors as$name=>$arguments){
        \Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');RetryTrace::$assertions=[];RetryTrace::$calls=[];SqsDoubles::$created=[];
        $test=new$class;
        try{(new \ReflectionMethod($test,'setUp'))->invoke($test);$test->$method(...$arguments);SqsDoubles::verifyAll();$cases[]=['source'=>$method,'vector'=>$name,'arguments'=>$arguments,'assertions'=>integrationAssertions(RetryTrace::$assertions,$method)];}
        catch(\Throwable $error){throw new \RuntimeException($method.' '.json_encode($arguments).': '.$error->getMessage(),0,$error);}
        finally{(new \ReflectionMethod($test,'tearDown'))->invoke($test);\Illuminate\Support\Carbon::setTestNow();}
    }
}
$app=new RetryReferenceApplication;
$manager=new \Illuminate\Redis\RedisManager($app,'phpredis',['default'=>['host'=>getenv('REDIS_HOST')?:'127.0.0.1','port'=>(int)getenv('REDIS_PORT'),'database'=>0,'timeout'=>0.5]]);
$queue=new \Illuminate\Queue\RedisQueue($manager,'oldest-policy');$oldest=[];
try{foreach(['[]','null','true','123','malformed','{}']as$payload){$queue->clear();$queue->pushRaw($payload);$oldest[]=['payload'=>$payload,'oldest'=>$queue->creationTimeOfOldestPendingJob()];}}
finally{$queue->clear();$manager->connection()->disconnect();}
file_put_contents($argv[2],json_encode(['reference'=>'Original Redis integration methods run unchanged on real Redis 7.2.12 through the original InteractsWithRedis trait and real PhpRedis 6.2.0/Predis 3.9.0. A Testbench application lifecycle/assertion adapter preserves setup, strict configured boundaries and original assertions. Unsupported process extensions remain explicit. After assertions pass, volatile identifiers and inert serialized command states normalize; unordered membership assertions (including the validated four-assertion blocks in the no-expiration case) sort canonically without changing ordered equality assertions. Six oldest-job observations supplement malformed/scalar raw payloads.','cases'=>$cases,'remainingMethods'=>$remaining,'oldest'=>$oldest],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
