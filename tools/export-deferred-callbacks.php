<?php
namespace LaravelDotnetReference;
require $argv[3];
require $argv[1].'/helpers.php';
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['deferred-callbacks']['installedFiles'] as $file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash) throw new \RuntimeException('Pinned source changed: '.$file);
$errors=[];
$handler=new class($errors) implements \Illuminate\Contracts\Debug\ExceptionHandler {
    public function __construct(public array &$errors) {}
    public function report(\Throwable $e) { $this->errors[]=$e->getMessage(); }
    public function shouldReport(\Throwable $e) { return true; }
    public function render($request, \Throwable $e) { throw $e; }
    public function renderForConsole($output, \Throwable $e) { throw $e; }
};
$container=new \Illuminate\Container\Container;
\Illuminate\Container\Container::setInstance($container);
$container->instance(\Illuminate\Contracts\Debug\ExceptionHandler::class,$handler);
$cases=[];
foreach(['nested','duplicates','renamed','forgotten','failure','filtered','numeric-names','forget-during-invocation','replace-during-invocation','predicate-error'] as $name) {
    $collection=new \Illuminate\Support\Defer\DeferredCallbackCollection;
    $trace=[]; $errors=[];
    $add=function($value,$key=null,$always=false)use($collection,&$trace){
        $callback=new \Illuminate\Support\Defer\DeferredCallback(function()use(&$trace,$value){$trace[]=$value;},$key,$always);
        $collection[]=$callback;return $callback;
    };
    if($name==='nested') {
        $collection[]=new \Illuminate\Support\Defer\DeferredCallback(function()use(&$trace,$add){$trace[]='first';$add('nested');},'first');
        $add('second');
    } elseif($name==='duplicates') { $add('old','same');$add('middle','middle');$add('new','same'); }
    elseif($name==='renamed') { $add('old','same');$add('new','other')->name('same'); }
    elseif($name==='forgotten') { $add('removed','same');$add('kept','other');$add('removed-again','same');$collection->forget('same'); }
    elseif($name==='failure') {
        $collection[]=new \Illuminate\Support\Defer\DeferredCallback(fn()=>throw new \RuntimeException('callback failed'),'error');$add('after');
    } elseif($name==='filtered') {
        $add('discarded','normal');$add('always','always')->always();
        $collection[]=new \Illuminate\Support\Defer\DeferredCallback(function()use(&$trace,$add){$trace[]='parent';$add('nested-discarded');$add('nested-always','nested',true);},'parent',true);
    } elseif($name==='numeric-names') { $add('one','1');$add('zero-padded','01');$add('scientific','1e0'); }
    elseif($name==='forget-during-invocation') {
        $collection[]=new \Illuminate\Support\Defer\DeferredCallback(function()use(&$trace,$collection){$trace[]='first';$collection->forget('first');},'first');$add('second','second');$add('third','third');
    } elseif($name==='replace-during-invocation') {
        $collection[]=new \Illuminate\Support\Defer\DeferredCallback(function()use(&$trace,$collection){$trace[]='first';$collection[1]=new \Illuminate\Support\Defer\DeferredCallback(function()use(&$trace){$trace[]='replacement';},'replacement');},'first');$add('second','second');
    } else { $add('pending','pending'); }
    $count=count($collection);
    try {
        if($name==='predicate-error')$collection->invokeWhen(fn()=>throw new \RuntimeException('predicate failed'));
        elseif($name==='filtered')$collection->invokeWhen(fn($callback)=>$callback->always);else $collection->invoke();
    } catch(\RuntimeException $error) { $errors[]='propagated: '.$error->getMessage(); }
    $cases[]=['name'=>$name,'count'=>$count,'trace'=>$trace,'errors'=>$errors,'remaining'=>count($collection)];
}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned production DeferredCallback/Collection observations; not the HTTP integration test methods','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
