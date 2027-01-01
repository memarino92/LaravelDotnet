<?php
namespace LaravelDotnetReference;
$deferredQueueReplay=true;
require __DIR__.'/export-deferred-completion.php';
foreach($manifest['fixtures']['http-application-termination']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
foreach(['Application','Terminating','Kernel']as$file)require $argv[1].'/'.$file.'.php';
class TerminationTrace { public array $events=[]; }
class TerminationReporter implements \Illuminate\Contracts\Debug\ExceptionHandler {
    public function __construct(public TerminationTrace $trace) {}
    public function report(\Throwable $error) { $this->trace->events[]='reported: '.$error->getMessage(); }
    public function shouldReport(\Throwable $error) { return true; }
    public function render($request,\Throwable $error) { throw $error; }
    public function renderForConsole($output,\Throwable $error) { throw $error; }
}
class PlainTerminationCommand {
    public function __construct(public string $value='default',public bool $fail=false) {}
    public function handle(TerminationTrace $trace) { $trace->events[]=$this->value;if($this->fail)throw new \RuntimeException('after-response failed'); }
}
class ExplicitTerminationHandler {
    public function __construct(public TerminationTrace $trace) {}
    public function handle(PlainTerminationCommand $command) { $this->trace->events[]='explicit-handler'; }
}
class TerminationCommand implements \Illuminate\Contracts\Queue\ShouldQueue {
    use \Illuminate\Bus\Queueable;
    public function __construct(public string $value,public bool $fail=false,public bool $defer=false) {}
    public function handle(TerminationTrace $trace) {
        $trace->events[]=$this->value;
        if($this->defer)\Illuminate\Support\defer(function()use($trace){$trace->events[]='late-deferred';});
        if($this->fail)throw new \RuntimeException('after-response failed');
    }
}
$cases=[];
foreach(['success','failure-response','failing-job','nested-termination','late-defer']as$name) {
    // Skip environment/bootstrap side effects while executing the actual application's
    // terminating registration/drain methods and actual kernel termination method.
    $app=(new \ReflectionClass(\Illuminate\Foundation\Application::class))->newInstanceWithoutConstructor();
    \Illuminate\Container\Container::setInstance($app);$app->instance(\Illuminate\Contracts\Container\Container::class,$app);
    $trace=new TerminationTrace;$app->instance(TerminationTrace::class,$trace);
    $events=new \Illuminate\Events\Dispatcher($app);$app->instance('events',$events);
    $app->instance(\Illuminate\Contracts\Events\Dispatcher::class,$events);
    (new DeferredProvider($app))->install();
    $handler=new TerminationReporter($trace);
    $app->instance(\Illuminate\Contracts\Debug\ExceptionHandler::class,$handler);
    $queue=new \Illuminate\Queue\SyncQueue;$queue->setContainer($app);$queue->setConnectionName('sync');
    $bus=new \Illuminate\Bus\Dispatcher($app,fn()=>$queue);
    $app->instance(\Illuminate\Contracts\Bus\Dispatcher::class,$bus);$app->instance(\Illuminate\Contracts\Bus\QueueingDispatcher::class,$bus);
    $events->listen(\Illuminate\Foundation\Events\Terminating::class,function()use($trace){$trace->events[]='terminating';});
    \Illuminate\Support\defer(function()use($trace){$trace->events[]='deferred';});
    \Illuminate\Support\defer(function()use($trace){$trace->events[]='always';},always:true);
    $command=new TerminationCommand('initial',$name==='failing-job',$name==='late-defer');
    $bus->dispatchAfterResponse($command);$command->value='after-response';
    $app->terminating(function()use($trace,$app,$name){$trace->events[]='application';if($name==='nested-termination')$app->terminating(function()use($trace){$trace->events[]='nested-application';});});
    $kernel=(new \ReflectionClass(\Illuminate\Foundation\Http\Kernel::class))->newInstanceWithoutConstructor();
    (new \ReflectionProperty($kernel,'app'))->setValue($kernel,$app);
    (new \ReflectionProperty($kernel,'middleware'))->setValue($kernel,[\Illuminate\Foundation\Http\Middleware\InvokeDeferredCallbacks::class]);
    $before=$trace->events;
    $kernel->terminate(\Illuminate\Http\Request::create('/'),new \Symfony\Component\HttpFoundation\Response('', $name==='failure-response'?500:200));
    if($name==='failing-job'&&!in_array('reported: after-response failed',$trace->events,true))throw new \RuntimeException('The actual job failure was not reported.');
    $cases[]=['name'=>$name,'before'=>$before,'trace'=>$trace->events,'remainingDeferred'=>count($app->make(\Illuminate\Support\Defer\DeferredCallbackCollection::class))];
}
$dispatchPolicies=[];
foreach(['disabled','disabled-failure','reenabled','explicit-handler','disabled-handler']as$name) {
    $app=(new \ReflectionClass(\Illuminate\Foundation\Application::class))->newInstanceWithoutConstructor();
    \Illuminate\Container\Container::setInstance($app);$app->instance(\Illuminate\Contracts\Container\Container::class,$app);
    $trace=new TerminationTrace;$app->instance(TerminationTrace::class,$trace);$app->instance(\Illuminate\Contracts\Debug\ExceptionHandler::class,new TerminationReporter($trace));
    $bus=new \Illuminate\Bus\Dispatcher($app);
    if($name!=='explicit-handler')$bus->withoutDispatchingAfterResponses();
    $bus->dispatchAfterResponse(new PlainTerminationCommand('default',$name==='disabled-failure'),str_contains($name,'handler')?new ExplicitTerminationHandler($trace):null);
    if($name==='reenabled') { $bus->withDispatchingAfterResponses();$bus->dispatchAfterResponse(new PlainTerminationCommand('second')); }
    $before=$trace->events;$app->terminate();$dispatchPolicies[]=['name'=>$name,'before'=>$before,'trace'=>$trace->events];
}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned production HTTP Kernel::terminate, Application termination callbacks and Bus Dispatcher::dispatchAfterResponse observations; application/kernel constructors bypass environment bootstrap, no original test methods claimed.','cases'=>$cases,'dispatchPolicies'=>$dispatchPolicies],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
