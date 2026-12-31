<?php
namespace LaravelDotnetReference;
$uriIdentifierReplay=true;
require __DIR__.'/export-uri-query-interactions.php';
foreach (['Connection.php','Queue.php','Delay.php','QueueRoutes.php','InteractsWithQueue.php'] as $file) require $argv[1].'/'.$file;
foreach ([\Illuminate\Bus\Dispatcher::class=>'Dispatcher.php',\Illuminate\Bus\Queueable::class=>'Queueable.php',\Illuminate\Support\Traits\ReadsClassAttributes::class=>'ReadsClassAttributes.php',\Illuminate\Support\Queue\Concerns\ResolvesQueueRoutes::class=>'ResolvesQueueRoutes.php'] as $class=>$file)
    if (hash_file('sha256',(new \ReflectionClass($class))->getFileName()) !== hash_file('sha256',$argv[1].'/'.$file)) throw new \RuntimeException('Installed bus source differs from pin: '.$class);
function busType($value) { $name=is_object($value)?get_class($value):$value;return substr($name,strrpos($name,'\\')+1); }
function busJob($job) { return ['class'=>busType($job),'connection'=>$job->connection??null,'queue'=>$job->queue??null,'delay'=>$job->delay??null]; }
class ExpectedBusArgument { public function __construct(public \Closure $test) {} }
class BusArguments {
    public static function type($class) { return new ExpectedBusArgument(fn($value)=>$value instanceof $class); }
    public static function satisfies($callback) { return new ExpectedBusArgument($callback); }
}
class BusExpectation {
    public array $arguments=[];public bool $called=false;
    public function __construct(public string $method) {}
    public function with(...$arguments) { $this->arguments=$arguments;return $this; }
}
class RecordingBusQueue implements \Illuminate\Contracts\Queue\Queue {
    public array $jobs=[],$expectations=[];private $connection;
    public function __construct($container=null) { $GLOBALS['busQueues'][]=$this; }
    public function expects($method) { $expectation=new BusExpectation($method);$this->expectations[]=$expectation;return $expectation; }
    private function record($method,$arguments,$jobs,$queue,$delay=null) {
        if ($this->expectations) {
            $found=false;
            foreach ($this->expectations as $expectation) {
                if ($expectation->called || $expectation->method!==$method || count($expectation->arguments)!==count($arguments)) continue;
                foreach ($expectation->arguments as $index=>$expected) if ($expected instanceof ExpectedBusArgument ? !($expected->test)($arguments[$index]) : $expected!==$arguments[$index]) continue 2;
                $expectation->called=true;$found=true;break;
            }
            if (!$found) throw new \RuntimeException('Unexpected original bus mock invocation: '.$method);
        }
        foreach ($jobs as $job) $this->jobs[]=[$job,$queue];
        $GLOBALS['events'][]=['op'=>$method,'jobs'=>array_map(busJob(...),$jobs),'queue'=>$queue,'delay'=>$delay];
        return 'queued';
    }
    public function assertPushedOnce($class) { if (count(array_filter($this->jobs,fn($row)=>$row[0] instanceof $class))!==1) throw new \RuntimeException('Original pushed-once assertion failed.'); }
    public function assertPushedOn($queue,$class) { if (!array_any($this->jobs,fn($row)=>$row[0] instanceof $class && $row[1]===$queue)) throw new \RuntimeException('Original pushed-on assertion failed.'); }
    public function assertNothingPushed() { if ($this->jobs) throw new \RuntimeException('Original empty-queue assertion failed.'); }
    public function push($job,$data='',$queue=null) { return $this->record('push',[$job,$data,$queue],[$job],$queue); }
    public function later($delay,$job,$data='',$queue=null) { return $this->record('later',[$delay,$job,$data,$queue],[$job],$queue,$delay); }
    public function bulk($jobs,$data='',$queue=null) { return $this->record('bulk',[$jobs,$data,$queue],$jobs,$queue); }
    public function pushOn($queue,$job,$data='') { return $this->push($job,$data,$queue); }
    public function laterOn($queue,$delay,$job,$data='') { return $this->later($delay,$job,$data,$queue); }
    public function size($queue=null) { return count($this->jobs); }
    public function pendingSize($queue=null) { return count($this->jobs); }
    public function delayedSize($queue=null) { return 0; }
    public function reservedSize($queue=null) { return 0; }
    public function creationTimeOfOldestPendingJob($queue=null) { return null; }
    public function pushRaw($payload,$queue=null,array $options=[]) { throw new \RuntimeException('Unexpected raw push.'); }
    public function pop($queue=null) { throw new \RuntimeException('Unexpected pop.'); }
    public function getConnectionName() { return $this->connection; }
    public function setConnectionName($name) { $this->connection=$name;return $this; }
}
class BusDouble { public static function for($class) { if ($class!==\Illuminate\Contracts\Queue\Queue::class) throw new \RuntimeException('Unexpected original double type.');return new RecordingBusQueue; } }
class_alias(BusDouble::class,'JMac\Testing\Double');class_alias(BusArguments::class,'JMac\Testing\Matching\Argument');
eval('namespace JMac\Testing\Integrations\PHPUnit; trait VerifiesDoubles {}');
class ObservedBusDispatcher extends \Illuminate\Bus\Dispatcher {
    public function __construct($container,$queueResolver=null) {
        $routes=$container->bound('queue.routes')?$container->make('queue.routes'):new \Illuminate\Queue\QueueRoutes;
        $forwards=(new \ReflectionProperty($routes,'forwards'))->getValue($routes);
        $GLOBALS['events'][]=['op'=>'new-bus','resolver'=>$queueResolver ? ($GLOBALS['busResolverKind']??'recording') : 'none','routes'=>array_combine(array_map(busType(...),array_keys($routes->all())),array_values($routes->all())),'forwards'=>$forwards];
        parent::__construct($container,$queueResolver ? function ($connection) use ($queueResolver) { $GLOBALS['events'][]=['op'=>'resolve-queue','connection'=>$connection];return $queueResolver($connection); } : null);
    }
    public function dispatch($command) {
        $GLOBALS['events'][]=['op'=>'dispatch','job'=>busJob($command)];$result=parent::dispatch($command);
        $GLOBALS['events'][]=['op'=>'dispatch-result','result'=>is_object($result)?['class'=>busType($result)]:$result];return $result;
    }
    public function bulk($jobs) { $jobs=is_array($jobs)?$jobs:iterator_to_array($jobs);$GLOBALS['events'][]=['op'=>'dispatch-bulk','jobs'=>array_map(busJob(...),$jobs)];return parent::bulk($jobs); }
    public function map(array $map) { $GLOBALS['events'][]=['op'=>'map','handlers'=>array_combine(array_map(busType(...),array_keys($map)),array_map(busType(...),array_values($map)))];return parent::map($map); }
}
$source=file_get_contents($argv[1].'/BusDispatcherTest.php');
$source=str_replace('use Illuminate\Bus\Dispatcher;','use LaravelDotnetReference\ObservedBusDispatcher as Dispatcher;',$source);
$source=str_replace('use Illuminate\Support\Testing\Fakes\QueueFake;','use LaravelDotnetReference\RecordingBusQueue as QueueFake;',$source);
file_put_contents($argv[1].'/ReplayBusDispatcherTest.php',$source);require $argv[1].'/ReplayBusDispatcherTest.php';
$methods=array_values(array_filter(get_class_methods(\Illuminate\Tests\Bus\BusDispatcherTest::class),fn($method)=>str_starts_with($method,'test')));$cases=[];
foreach ($methods as $method) {
    $events=[];$busQueues=[];(new \Illuminate\Tests\Bus\BusDispatcherTest)->$method();
    foreach ($busQueues as $queue) foreach ($queue->expectations as $expectation) if (!$expectation->called) throw new \RuntimeException('Original bus mock expectation was not reached.');
    $cases[]=['source'=>$method,'events'=>$events];
}
class SelfHandlingQueueCommand extends \Illuminate\Tests\Bus\BusDispatcherQueueable { public function handle() { return 'handled'; } }
class SelfHandlingMarkedCommand implements \Illuminate\Contracts\Queue\ShouldQueue { public function handle() { return 'handled'; } }
function runBus($dispatcher,$method,$command,$handler=null) {
    if ($method==='dispatch') { try { $dispatcher->dispatch($command); } catch (\RuntimeException $error) { $GLOBALS['events'][]=['op'=>'dispatch-error','message'=>$error->getMessage()]; } return; }
    $GLOBALS['events'][]=['op'=>$method,'job'=>busJob($command),'handler'=>$handler?busType($handler):null];
    try { $result=$dispatcher->$method($command,...($handler?[$handler]:[]));$GLOBALS['events'][]=['op'=>'dispatch-result','result'=>is_object($result)?['class'=>busType($result)]:$result]; }
    catch (\RuntimeException $error) { $GLOBALS['events'][]=['op'=>'dispatch-error','message'=>$error->getMessage()]; }
}
foreach (['dispatchNow','dispatchSync','dispatch'] as $method) foreach (['none','recording','invalid'] as $resolverKind) foreach ([SelfHandlingQueueCommand::class,SelfHandlingMarkedCommand::class] as $class) {
    $events=[];$busQueues=[];$busResolverKind=$resolverKind;$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);
    $queue=new RecordingBusQueue;$resolver=$resolverKind==='none'?null:fn()=>$resolverKind==='invalid'?null:$queue;
    $dispatcher=new ObservedBusDispatcher($container,$resolver);runBus($dispatcher,$method,new $class);
    $cases[]=['source'=>'direct-dispatch-values','events'=>$events];
}
$events=[];$busQueues=[];$busResolverKind='recording';$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);
$queue=new RecordingBusQueue;$dispatcher=new ObservedBusDispatcher($container,fn()=>$queue);
$command=(new \Illuminate\Tests\Bus\BusDispatcherTestQueueableChildCommand)->onConnection('override')->onQueue('override');runBus($dispatcher,'dispatch',$command);
$cases[]=['source'=>'inherited-attribute-overrides','events'=>$events];
$events=[];$busResolverKind='none';$dispatcher=new ObservedBusDispatcher(new \Illuminate\Container\Container);
runBus($dispatcher,'dispatchNow',new \Illuminate\Tests\Bus\StandAloneCommand,new \Illuminate\Tests\Bus\StandAloneHandler);
$cases[]=['source'=>'explicit-handler','events'=>$events];
foreach (['wrap','short'] as $mode) {
    $events=[];$busResolverKind='none';$dispatcher=new ObservedBusDispatcher(new \Illuminate\Container\Container);
    $events[]=['op'=>'pipe-through','mode'=>$mode];
    $dispatcher->pipeThrough([$mode==='wrap'?fn($command,$next)=>'before:'.$next($command).':after':fn()=>'short']);
    runBus($dispatcher,'dispatchNow',new SelfHandlingQueueCommand);$cases[]=['source'=>'dispatch-pipeline','events'=>$events];
}
class TracingCommand { public function handle() { $GLOBALS['events'][]=['op'=>'handled','job'=>'TracingCommand']; } }
$events=[];$busResolverKind='recording';$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$queue=new RecordingBusQueue;$dispatcher=new ObservedBusDispatcher($container,fn()=>$queue);
$job=fn($connection,$name,$delay=null)=>(new \Illuminate\Tests\Bus\BusDispatcherQueueable)->onConnection($connection)->onQueue($name)->delay($delay);
$dispatcher->bulk([$job('one','low',10),new TracingCommand,$job('two','high'),$job('one','low'),$job('a:b','c'),$job('a','b:c'),$job(null,''),$job('',null)]);
$cases[]=['source'=>'bulk-grouping-values','events'=>$events];
#[\Illuminate\Queue\Attributes\Queue('attribute')]
class AttributePropertyCommand implements \Illuminate\Contracts\Queue\ShouldQueue { public $queue='default'; }
class AttributePropertyChildCommand extends AttributePropertyCommand { public $queue='child'; }
foreach (['default','changed',null,'','attribute'] as $value) {
    $events=[];$busResolverKind='recording';$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$queue=new RecordingBusQueue;$dispatcher=new ObservedBusDispatcher($container,fn()=>$queue);
    $command=new AttributePropertyCommand;$command->queue=$value;runBus($dispatcher,'dispatch',$command);$cases[]=['source'=>'attribute-property-defaults','events'=>$events];
}
$events=[];$busResolverKind='recording';$queue=new RecordingBusQueue;$dispatcher=new ObservedBusDispatcher(new \Illuminate\Container\Container,fn()=>$queue);runBus($dispatcher,'dispatch',new AttributePropertyChildCommand);
$cases[]=['source'=>'inherited-attribute-property','events'=>$events];
foreach (['parent','interface','parent-interface','exact','forwarded-route'] as $mode) {
    $events=[];$busResolverKind='recording';$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$routes=new \Illuminate\Queue\QueueRoutes;
    if (str_contains($mode,'interface') || $mode==='exact') $routes->set(\Illuminate\Contracts\Queue\ShouldQueue::class,'interface','interface-connection');
    if (str_contains($mode,'parent') || $mode==='exact') $routes->set(\Illuminate\Tests\Bus\BusDispatcherQueueable::class,'parent','parent-connection');
    if ($mode==='exact') $routes->set(SelfHandlingQueueCommand::class,'exact','exact-connection');
    if ($mode==='forwarded-route') { $routes->set(SelfHandlingQueueCommand::class,'reports');$routes->forward('reports','processing','cloud'); }
    $container->instance('queue.routes',$routes);$queue=new RecordingBusQueue;$dispatcher=new ObservedBusDispatcher($container,fn()=>$queue);runBus($dispatcher,'dispatch',new SelfHandlingQueueCommand);
    $cases[]=['source'=>'queue-route-precedence','events'=>$events];
}
\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
