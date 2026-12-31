<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach ($manifest['fixtures']['queue-interactions']['installedFiles'] as $file=>$hash)
    if (hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash) throw new \RuntimeException('Queue interaction source differs from pin: '.$file);
class AssertionFailedError extends \Exception {}
class StaticAssertions {
    public static function assertSame($expected,$actual,$message='') { if ($expected!==$actual) throw new AssertionFailedError($message?:'Equality failed.'); }
    public static function assertEquals($expected,$actual,$message='') { if ($expected!=$actual) throw new AssertionFailedError($message?:'Equality failed.'); }
    public static function assertTrue($value,$message='') { self::assertSame(true,$value,$message); }
    public static function assertFalse($value,$message='') { self::assertSame(false,$value,$message); }
    public static function assertInstanceOf($class,$value,$message='') { if (!$value instanceof $class) throw new AssertionFailedError($message?:'Instance assertion failed.'); }
}
class_alias(StaticAssertions::class,'PHPUnit\Framework\Assert');class_alias(StaticAssertions::class,'PHPUnit\Framework\TestCase');
function value($value) {
    if ($value instanceof \Throwable) return ['type'=>'exception','class'=>shortName($value),'message'=>$value->getMessage(),'code'=>$value->getCode()];
    if ($value instanceof \DateTimeInterface) return ['type'=>'date','value'=>$value->format('Y-m-d\TH:i:s.uP')];
    if ($value instanceof \DateInterval) return ['type'=>'interval','seconds'=>$value->s];
    return $value;
}
function shortName($value) { return (new \ReflectionClass($value))->getShortName(); }
function state($job) {
    if ($job===null) return null;
    return ['fake'=>$job instanceof \Illuminate\Queue\Jobs\FakeJob,'attempts'=>$job->attempts(),'backoff'=>method_exists($job,'backoff')?$job->backoff():null,'deleted'=>$job->isDeleted(),'released'=>$job->isReleased(),'failed'=>$job->hasFailed(),'delay'=>value($job->releaseDelay??null),'error'=>value($job->failedWith??null)];
}
function observe($command,$method,$arguments,$invoke) {
    $record=$GLOBALS['depth']++===0;$before=$record?state($command->job):null;
    try { $result=$invoke();$error=null; }
    catch (\Throwable $failure) { $error=$failure; }
    finally { $GLOBALS['depth']--; }
    if ($record) $GLOBALS['events'][]=['method'=>$method,'arguments'=>array_map(value(...),$arguments),'result'=>isset($result)&&$result===$command?'self':value($result??null),'before'=>$before,'after'=>state($command->job),'error'=>$error?shortName($error):null,'message'=>$error?->getMessage()];
    if ($error) throw $error;
    return $result;
}
$methods=['attempts','delete','fail','release','releaseUsingBackoff','withFakeQueueInteractions','assertDeleted','assertNotDeleted','assertFailed','assertFailedWith','assertNotFailed','assertReleased','assertNotReleased','setJob'];
$declaration='namespace LaravelDotnetReference; trait ObservedInteractions { use \\Illuminate\\Queue\\InteractsWithQueue {';
foreach ($methods as $method) $declaration.=$method.' as private native'.ucfirst($method).';';
$declaration.='}';
foreach ($methods as $method) $declaration.='public function '.$method.'(...$arguments) { return observe($this,"'.$method.'",$arguments,fn()=> $this->native'.ucfirst($method).'(...$arguments)); }';
$declaration.='}';eval($declaration);
class InteractionCommand { use ObservedInteractions; }
class Satisfies { public function __construct(public $callback) {} }
class Argument { public static function satisfies($callback) { return new Satisfies($callback); } }
class Expectation { public function __construct(public $job) {} public function with($matcher) { $this->job->matcher=$matcher;return $this; } }
class RecordingJob extends \Illuminate\Queue\Jobs\FakeJob {
    public $matcher;public bool $called=false;
    public function expects($method) { if ($method!=='fail') throw new \RuntimeException('Unexpected mock method.');return new Expectation($this); }
    public function fail($error=null) { if (!(($this->matcher->callback)($error))) throw new \RuntimeException('Original fail matcher failed.');$this->called=true;parent::fail($error); }
}
class Double { public static function for($class) { if ($class!==\Illuminate\Contracts\Queue\Job::class) throw new \RuntimeException('Unexpected mock class.');$job=new RecordingJob;$GLOBALS['doubles'][]=$job;return $job; } }
class_alias(Argument::class,'JMac\Testing\Matching\Argument');class_alias(Double::class,'JMac\Testing\Double');eval('namespace JMac\Testing\Integrations\PHPUnit; trait VerifiesDoubles {}');
$source=str_replace('use Illuminate\Queue\InteractsWithQueue;','use LaravelDotnetReference\ObservedInteractions as InteractsWithQueue;',file_get_contents($argv[1].'/InteractsWithQueueTest.php'));
file_put_contents($argv[1].'/ReplayInteractsWithQueueTest.php',$source);require $argv[1].'/ReplayInteractsWithQueueTest.php';
\Illuminate\Support\Carbon::setTestNow('2026-01-01T00:00:00.500000+00:00');
$originalMethods=[];$cases=[];
foreach (get_class_methods(\Illuminate\Tests\Queue\InteractsWithQueueTest::class) as $method) if (str_starts_with($method,'test')) {
    $events=[];$depth=0;$doubles=[];(new \Illuminate\Tests\Queue\InteractsWithQueueTest)->$method();
    foreach ($doubles as $double) if (!$double->called) throw new \RuntimeException('Original mock expectation not reached.');
    $originalMethods[]=$method;$cases[]=['source'=>$method,'events'=>$events];
}
function runCase($source,$setup,$calls) {
    $events=[];$GLOBALS['events']=[];$GLOBALS['depth']=0;$command=new InteractionCommand;$setup($command);
    foreach ($calls as [$method,$args]) try { $command->$method(...$args); } catch (\Throwable) {}
    $GLOBALS['cases'][]=['source'=>$source,'events'=>$GLOBALS['events']];
}
foreach ([null,0,1,15,'10,30,60','',',','1,,3','-5,2.9, 10seconds','bad,5','1e2,4','9223372036854775808'] as $backoff)
foreach ([0,1,2,3,5,-1] as $attempts) runCase('backoff-values',function($command) use($backoff,$attempts) { $command->job=new class($backoff,$attempts) extends \Illuminate\Queue\Jobs\FakeJob { public function __construct(private $schedule,private $count) {} public function backoff(){return $this->schedule;} public function attempts(){return $this->count;} }; },[['releaseUsingBackoff',[]],['attempts',[]]]);
foreach ([false,true] as $fake) foreach ([null,'Whoops!',new \Exception('work'),new \RuntimeException('work',123),15,[]] as $error) {
    $setup=function($command) use($fake) { if($fake) $command->job=new \Illuminate\Queue\Jobs\FakeJob; };
    runCase('failure-values',$setup,[['fail',[$error]],['assertFailed',[]],['assertNotFailed',[]],['assertFailedWith',[$error??new \Exception('missing')]]]);
}
foreach ([null,0,1,'1',1.5,-5,new \DateTimeImmutable('2026-01-01T00:00:10+00:00'),new \DateTimeImmutable('2025-12-31T23:59:59+00:00'),new \DateInterval('PT10S')] as $delay)
    runCase('release-values',fn($command)=>$command->job=new \Illuminate\Queue\Jobs\FakeJob,[['release',[$delay]],['assertReleased',[$delay]],['assertReleased',[99]],['assertNotReleased',[]]]);
foreach ([false,true] as $fake) runCase('interaction-state',function($command) use($fake) {if($fake)$command->job=new \Illuminate\Queue\Jobs\FakeJob;},[['attempts',[]],['assertNotDeleted',[]],['assertDeleted',[]],['assertNotReleased',[]],['assertReleased',[]],['delete',[]],['assertDeleted',[]],['assertNotDeleted',[]],['withFakeQueueInteractions',[]],['assertNotDeleted',[]],['assertNotFailed',[]],['assertNotReleased',[]]]);
\Illuminate\Support\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['originalMethods'=>$originalMethods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_PRESERVE_ZERO_FRACTION|JSON_THROW_ON_ERROR)."\n");
