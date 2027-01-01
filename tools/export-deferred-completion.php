<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['deferred-completion']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
foreach(['helpers','Dispatchable','InteractsWithUniqueJobs','PendingDispatch','InvokeDeferredCallbacks','FoundationServiceProvider','TestSyncJob']as$file)require $argv[1].'/'.$file.'.php';
class DeferredProvider extends \Illuminate\Foundation\Providers\FoundationServiceProvider {
    public function install() { $this->registerDeferHandler(); }
}
class DeferredApplication extends \Illuminate\Container\Container {
    public bool $console=true;
    public function runningInConsole() { return $this->console; }
}
class DeferredTestHost {
    public array $assertions=[];
    public \Illuminate\Container\Container $app;
    public function __construct() {
        $this->app=$app=new DeferredApplication;
        \Illuminate\Container\Container::setInstance($app);
        $app->instance(\Illuminate\Contracts\Container\Container::class,$app);
        $events=new \Illuminate\Events\Dispatcher($app);$app->instance('events',$events);
        (new DeferredProvider($app))->install();
        $router=new \Illuminate\Routing\Router($events,$app);$app->instance('router',$router);
        $app->bind(\Illuminate\Routing\Contracts\CallableDispatcher::class,\Illuminate\Routing\CallableDispatcher::class);
        \Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($app);
        $queue=new \Illuminate\Queue\SyncQueue;$queue->setContainer($app);$queue->setConnectionName('sync');
        $bus=new \Illuminate\Bus\Dispatcher($app,fn()=>$queue);
        $app->instance(\Illuminate\Contracts\Bus\Dispatcher::class,$bus);
        $app->instance(\Illuminate\Contracts\Bus\QueueingDispatcher::class,$bus);
    }
    public function get($uri) {
        $request=\Illuminate\Http\Request::create($uri);
        $response=$this->app['router']->dispatch($request);
        (new \Illuminate\Foundation\Http\Middleware\InvokeDeferredCallbacks)->terminate($request,$response);
        return $response;
    }
    public function assertTrue($actual) { if($actual!==true)throw new \RuntimeException('Original assertTrue failed.');$this->assertions[]=['true',$actual]; }
    public function assertSame($expected,$actual) { if($expected!==$actual)throw new \RuntimeException('Original assertSame failed.');$this->assertions[]=['same',$actual]; }
}
if($deferredQueueReplay??false)return;
class_alias(DeferredTestHost::class,'Orchestra\Testbench\TestCase');
require $argv[1].'/DeferredCallbackTest.php';
$class=\Illuminate\Tests\Integration\Support\DeferredCallbackTest::class;$cases=[];
foreach(get_class_methods($class)as$method) {
    if(!str_starts_with($method,'test_'))continue;
    $test=new$class;$test->$method();$cases[]=['source'=>$method,'assertions'=>$test->assertions];
}
$policies=[];
foreach([
    ['response',200],['response',399],['response',400],['response',500],
    ['command',0,true],['command',1,true],['command',0,false],
    ['job','sync',false,false],['job','deferred',true,false],['job','database',false,false],['job','database',true,false],['job','database',false,true],
]as$args) {
    $host=new DeferredTestHost;$app=$host->app;$trace=[];
    \Illuminate\Support\defer(function()use(&$trace){$trace[]='normal';},'normal');
    \Illuminate\Support\defer(function()use(&$trace){$trace[]='always';},'always',true);
    if($args[0]==='response') (new \Illuminate\Foundation\Http\Middleware\InvokeDeferredCallbacks)->terminate(\Illuminate\Http\Request::create('/'),new \Symfony\Component\HttpFoundation\Response('', $args[1]));
    elseif($args[0]==='command') {
        $app->console=$args[2];
        $app['events']->dispatch(new \Illuminate\Console\Events\CommandFinished('test',new \Symfony\Component\Console\Input\ArrayInput([]),new \Symfony\Component\Console\Output\NullOutput,$args[1]));
    } else {
        $job=new \Illuminate\Queue\Jobs\SyncJob($app,'{}',$args[1],'q');if($args[3])$job->markAsFailed();
        $app['events']->dispatch(new \Illuminate\Queue\Events\JobAttempted($args[1],$job,$args[2]?new \RuntimeException('job failed'):null));
    }
    $policies[]=['arguments'=>$args,'trace'=>$trace,'remaining'=>count($app->make(\Illuminate\Support\Defer\DeferredCallbackCollection::class))];
}
file_put_contents($argv[2],json_encode(['reference'=>'Two unchanged DeferredCallbackTest methods with production Router, SyncQueue, bus, deferred provider and terminable middleware; minimal Testbench host supplies request lifecycle and assertions. Supplemental production completion policy vectors.','cases'=>$cases,'policies'=>$policies],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
