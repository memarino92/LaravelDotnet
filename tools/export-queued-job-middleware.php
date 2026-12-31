<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queued-job-middleware']['installedFiles'] as $file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Queued middleware source differs from pin: '.$file);
class Assertions {
    public $app;
    public function __construct() { $this->app=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($this->app); }
    public function assertTrue($value) { if($value!==true)throw new \RuntimeException('Original queued handler assertion failed.'); }
    public function assertInstanceOf($type,$value) { $this->assertTrue($value instanceof $type); }
}
class_alias(Assertions::class,'Orchestra\Testbench\TestCase');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
function state($job) {return ['deleted'=>$job->isDeleted(),'released'=>$job->isReleased(),'failed'=>$job->hasFailed(),'delay'=>$job->releaseDelay??null,'failedWith'=>$job->failedWith?->getMessage()];}
class ObservedHandler extends \Illuminate\Queue\CallQueuedHandler {
    protected function ensureUniqueJobLockIsReleased($command) {
        if($this->commandShouldBeUnique($command)) MiddlewareCommand::$trace[]='unique-release';
    }
    public function call($job,$data) {
        $error=null;try{$result=parent::call($job,$data);}catch(\Throwable $failure){$error=$failure;}
        $class=get_class(unserialize($data['command']));
        $GLOBALS['observed'][]=['state'=>state($job),'handled'=>property_exists($class,'handled')?$class::$handled:null,
            'middlewareMatched'=>is_a($class,\Illuminate\Tests\Integration\Queue\AbstractCallQueuedHandlerTestJobWithMiddleware::class,true)?\Illuminate\Tests\Integration\Queue\AbstractCallQueuedHandlerTestJobWithMiddleware::$middlewareCommand instanceof $class:null,
            'dispatchMiddleware'=>$_SERVER['__test.dispatchMiddleware']??false,'trace'=>MiddlewareCommand::$trace,
            'error'=>$error?(new \ReflectionClass($error))->getShortName():null,'message'=>$error?->getMessage()];
        if($error)throw $error;return $result??null;
    }
}
$source=str_replace('use Illuminate\Queue\CallQueuedHandler;','use LaravelDotnetReference\ObservedHandler as CallQueuedHandler;',file_get_contents($argv[1].'/CallQueuedHandlerTest.php'));
file_put_contents($argv[1].'/ReplayCallQueuedHandlerTest.php',$source);require $argv[1].'/ReplayCallQueuedHandlerTest.php';
class MiddlewareCommand {
    use \Illuminate\Bus\Queueable,\Illuminate\Queue\InteractsWithQueue;
    public static $trace=[];public $providedStages=[];public $mode='handle';
    public function middleware(){return array_map(fn($stage)=>new OrderedMiddleware($stage),$this->providedStages);}
    public function failed($error){self::$trace[]='failed:'.$error->getMessage();}
    public function handle(){self::$trace[]='handle';if($this->mode==='release')$this->release(10);if($this->mode==='fail')$this->fail('work');if($this->mode==='throw')throw new \LogicException('work');}
}
class UniqueMiddlewareCommand extends MiddlewareCommand implements \Illuminate\Contracts\Queue\ShouldBeUnique {}
class UntilProcessingMiddlewareCommand extends UniqueMiddlewareCommand implements \Illuminate\Contracts\Queue\ShouldBeUniqueUntilProcessing {}
class OrderedMiddleware {
    public function __construct(public $mode){}
    public function handle($command,$next){MiddlewareCommand::$trace[]='before:'.$this->mode;
        if($this->mode==='stop')return;
        if($this->mode==='release'){$command->release(5);return;}
        if($this->mode==='fail'){$command->fail('middleware');return;}
        if($this->mode==='throw')throw new \LogicException('middleware');
        try{return $next($command);}finally{MiddlewareCommand::$trace[]='after:'.$this->mode;}
    }
}
$originalMethods=['testJobCanBeDispatched','testJobCanBeDispatchedThroughMiddleware','testJobCanBeDispatchedThroughMiddlewareOnDispatch'];$cases=[];
foreach($originalMethods as $method){$observed=[];MiddlewareCommand::$trace=[];unset($_SERVER['__test.dispatchMiddleware']);(new \Illuminate\Tests\Integration\Queue\CallQueuedHandlerTest)->$method();$cases[]=['source'=>$method,'observed'=>$observed];}
foreach(['handle','release','fail','throw'] as $mode)
foreach([[],['one'],['one','two'],['stop'],['release'],['fail'],['throw']] as $stages){
    $observed=[];MiddlewareCommand::$trace=[];unset($_SERVER['__test.dispatchMiddleware']);$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);
    $command=new MiddlewareCommand;$command->mode=$mode;$command->providedStages=['provided'];$command->through(array_map(fn($stage)=>new OrderedMiddleware($stage),$stages));
    $handler=new ObservedHandler(new \Illuminate\Bus\Dispatcher($container),$container);$job=new \Illuminate\Queue\Jobs\FakeJob;
    try{$handler->call($job,['command'=>serialize($command)]);}catch(\Throwable){}
    $cases[]=['source'=>'middleware-values','mode'=>$mode,'stages'=>$stages,'observed'=>$observed];
}
foreach(['unique'=>UniqueMiddlewareCommand::class,'until-processing'=>UntilProcessingMiddlewareCommand::class] as $kind=>$class)
foreach([1,2] as $attempts) foreach(['','owner'] as $owner)
foreach(['pass','stop','release','throw'] as $stage) {
    $observed=[];MiddlewareCommand::$trace=[];unset($_SERVER['__test.dispatchMiddleware']);$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);
    $command=new $class;$command->uniqueLockOwner=$owner;$command->through([new OrderedMiddleware($stage)]);
    $handler=new ObservedHandler(new \Illuminate\Bus\Dispatcher($container),$container);$job=new \Illuminate\Queue\Jobs\FakeJob;$job->attempts=$attempts;
    try{$handler->call($job,['command'=>serialize($command)]);}catch(\Throwable){}
    $cases[]=['source'=>'unique-middleware-values','kind'=>$kind,'attempts'=>$attempts,'owner'=>$owner,'mode'=>'handle','stages'=>[$stage],'observed'=>$observed];
}
foreach(['unique'=>UniqueMiddlewareCommand::class,'until-processing'=>UntilProcessingMiddlewareCommand::class] as $kind=>$class) {
    $observed=[];MiddlewareCommand::$trace=[];unset($_SERVER['__test.dispatchMiddleware']);$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);
    $command=new $class;$command->mode='throw';$command->through([new OrderedMiddleware('pass')]);
    $handler=new ObservedHandler(new \Illuminate\Bus\Dispatcher($container),$container);$job=new \Illuminate\Queue\Jobs\FakeJob;$data=['command'=>serialize($command)];
    try{$handler->call($job,$data);}catch(\Throwable $error){$handler->failed($data,$error,'job-uuid',$job);}
    $observed[0]['trace']=MiddlewareCommand::$trace;
    $cases[]=['source'=>'failure-callback-values','kind'=>$kind,'mode'=>'throw','stages'=>['pass'],'invokeFailure'=>true,'observed'=>$observed];
}
\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>$originalMethods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
