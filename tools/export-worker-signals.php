<?php
namespace Illuminate\Queue {
    function pcntl_async_signals($enabled) { $GLOBALS['signalAsync'][]=$enabled; return true; }
    function pcntl_signal($signal,$callback) { $GLOBALS['signalCallbacks'][$signal]=$callback; return true; }
}
namespace LaravelDotnetReference {
    require $argv[3];
    if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
    $manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
    foreach($manifest['fixtures']['worker-signals']['installedFiles']as$file=>$hash)
        if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
    foreach(['SIGQUIT'=>3,'SIGTERM'=>15,'SIGINT'=>2,'SIGUSR2'=>12,'SIGCONT'=>18]as$name=>$value)
        if(!defined($name))define($name,$value);
    // Only the event-dispatcher boundary is needed by the unchanged production registration method.
    class SignalWorker extends \Illuminate\Queue\Worker {
        public function __construct($events) { $this->events=$events; }
        public function register($connection,$queue,$options) { $this->listenForSignals($connection,$queue,$options); }
    }
    $cases=[];
    foreach([false,true]as$withContext)foreach(['SIGQUIT','SIGTERM','SIGINT','SIGUSR2','SIGCONT','pause-resume-pause']as$name){
        $GLOBALS['signalAsync']=[];$GLOBALS['signalCallbacks']=[];$events=[];
        $dispatcher=new \Illuminate\Events\Dispatcher;$worker=new SignalWorker($dispatcher);
        $options=$withContext?new \Illuminate\Queue\WorkerOptions:null;$connection=$withContext?'database':null;$queue=$withContext?'high,default':null;
        $dispatcher->listen('*',function($eventName,$arguments)use(&$events,$worker,$options){
            $event=$arguments[0];
            if($event->workerOptions!==$options)throw new \RuntimeException('Native options identity changed.');
            $events[]=['type'=>class_basename($event),'connection'=>$event->connectionName,'queue'=>$event->queue,'signal'=>$event->signal??null,'optionsSame'=>true,'shouldQuit'=>$worker->shouldQuit,'paused'=>$worker->paused];
        });
        $worker->register($connection,$queue,$options);
        if($GLOBALS['signalAsync']!==[true]||count($GLOBALS['signalCallbacks'])!==5)throw new \RuntimeException('Native registration contract changed.');
        $sequence=$name==='pause-resume-pause'?['SIGUSR2','SIGCONT','SIGUSR2']:[$name];
        foreach($sequence as$signalName){$signal=constant($signalName);$GLOBALS['signalCallbacks'][$signal]($signal);}
        $cases[]=['name'=>$name,'withContext'=>$withContext,'registered'=>array_keys($GLOBALS['signalCallbacks']),'events'=>$events,'shouldQuit'=>$worker->shouldQuit,'paused'=>$worker->paused];
    }
    file_put_contents($argv[2],json_encode(['reference'=>'Twelve observations invoke the unchanged pinned Worker::listenForSignals method and its actual callbacks. A constructor adapter supplies only a real event dispatcher. Namespaced PCNTL boundaries record async registration and capture callbacks without delivering OS signals; event listeners verify options identity and observe state at dispatch. Existing queue-worker fixtures separately execute all original QueueWorkerTest methods. This capture does not claim OS delivery, process shutdown or CLR hosting behavior.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
}
