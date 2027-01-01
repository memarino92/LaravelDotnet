<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['queue-listener']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class ListenerTrace {public static array $calls=[],$processes=[];}
class ObservedListener extends \Illuminate\Queue\Listener {
    public function makeProcess($connection,$queue,\Illuminate\Queue\ListenerOptions $options){
        $process=parent::makeProcess($connection,$queue,$options);ListenerTrace::$processes[]=$process;return$process;
    }
}
class ListenerProcessDouble extends \Symfony\Component\Process\Process {
    use SqsExpectations;
    public function __construct(){parent::__construct([PHP_BINARY,'--version']);}
    public function passthru(){return$this;}
    public function run(?callable $callback=null,array $env=[]):int{$result=$this->boundary('run',func_get_args())??0;ListenerTrace::$calls[]=['kind'=>'run','callback'=>is_callable($callback),'environment'=>$env,'result'=>$result];return$result;}
}
class ListenerBoundaryDouble extends ObservedListener {
    use SqsExpectations;
    public function __construct(){parent::__construct(__DIR__);}
    public function passthru(){return$this;}
    public function memoryExceeded($memory){$result=$this->boundary('memoryExceeded',func_get_args());ListenerTrace::$calls[]=['kind'=>'memoryExceeded','memory'=>$memory,'result'=>$result];return$result;}
    public function stop(){$result=$this->boundary('stop',func_get_args());ListenerTrace::$calls[]=['kind'=>'stop'];return$result;}
}
SqsDoubles::$factories[\Symfony\Component\Process\Process::class]=fn()=>new ListenerProcessDouble;
SqsDoubles::$factories[ObservedListener::class]=fn()=>new ListenerBoundaryDouble;
class ListenerAssertions extends RetryAssertions {
    public function assertEquals($expected,$actual){
        if((!is_scalar($expected)&&$expected!==null)||(!is_scalar($actual)&&$actual!==null))throw new \RuntimeException('Unsupported listener equality operand.');
        if($expected!=$actual)throw new \RuntimeException('Original listener equality assertion failed.');
        RetryTrace::$assertions[]=['equals',$actual];
    }
}
$source=file_get_contents($argv[1].'/QueueListenerTest.php');
$source=str_replace('use Illuminate\\Queue\\Listener;','use LaravelDotnetReference\\ObservedListener as Listener;',$source);
$source=str_replace('use PHPUnit\\Framework\\TestCase;','use LaravelDotnetReference\\ListenerAssertions as TestCase;',$source);
eval(substr($source,5));
function listenerProcess($process){
    $property=new \ReflectionProperty(\Symfony\Component\Process\Process::class,'commandline');$command=$property->getValue($process);
    if(!is_array($command))throw new \RuntimeException('Expected a native argument vector.');
    if($command[0]!==\Illuminate\Support\php_binary()||$command[1]!==\Illuminate\Support\artisan_binary())throw new \RuntimeException('Native worker host changed.');
    $command[0]='<php-binary>';$command[1]='<artisan-binary>';
    return['arguments'=>$command,'workingDirectory'=>'<command-path>','timeout'=>$process->getTimeout()];
}
function listenerObservation($value){
    if(is_array($value))return array_map(listenerObservation(...),$value);
    if(is_string($value)){
        foreach(ListenerTrace::$processes as$process){
            if($value===$process->getCommandLine())return['command'=>listenerProcess($process)['arguments']];
            if($value===$process->getWorkingDirectory())return'<command-path>';
        }
    }
    return$value;
}
$cases=[];$class=\Illuminate\Tests\Queue\QueueListenerTest::class;
foreach(get_class_methods($class)as$method){
    if(!str_starts_with($method,'test'))continue;
    ListenerTrace::$calls=[];ListenerTrace::$processes=[];RetryTrace::$assertions=[];SqsDoubles::$created=[];
    $test=new$class;$test->$method();SqsDoubles::verifyAll();
    $cases[]=['source'=>$method,'calls'=>ListenerTrace::$calls,'processes'=>array_map(listenerProcess(...),ListenerTrace::$processes),'assertions'=>listenerObservation(RetryTrace::$assertions)];
}
file_put_contents($argv[2],json_encode(['reference'=>'All five original QueueListenerTest methods execute unchanged. Import adapters supply an observational Listener subclass and a scalar equality assertion host; production Listener/Process command construction remains genuine. Explicit process-run, parent-memory and stop doubles preserve the original configured boundaries, typed run default and verified call counts; no child process is spawned by these unit cases. Original assertions run before executable/path placeholders and argv canonicalization; command vectors retain every option and its order.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
