<?php
namespace LaravelDotnetReference;
require $argv[3];require $argv[1].'/Dispatchable.php';require $argv[1].'/PendingChain.php';
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['pending-chains']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
function value($value){if(is_array($value))return array_map(__NAMESPACE__.'\\value',$value);if(is_object($value))return['job'=>$value->id??(new \ReflectionClass($value))->getShortName()];return$value;}
class Assertions {
 public function __construct(){$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$container->instance('bus',new \Illuminate\Bus\Dispatcher($container));$container->alias('bus',\Illuminate\Contracts\Bus\Dispatcher::class);\Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($container);}
 protected function setUp():void{}
 public function assertEquals($expected,$actual){if($expected!=$actual)throw new \RuntimeException('Original chain equality assertion failed.');$GLOBALS['assertions'][]=['equals',value($actual)];}
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original chain same assertion failed.');$GLOBALS['assertions'][]=['same',value($actual)];}
}
class_alias(Assertions::class,'Illuminate\Tests\Integration\Queue\QueueTestCase');eval('namespace Illuminate\Foundation\Testing;trait DatabaseMigrations {}');require $argv[1].'/JobChainingTest.php';
$methods=['testChainCanBeAppended','testChainCanBeAppendedWithInitialJob','testChainRemovesFalsy','testChainAppendRemovesFalsy','testChainCanBePrepended','testChainCanBePrependedWithInitialJob','testChainPrependRemovesFalsy','testChainConditionable','testBatchConditionable'];$class=\Illuminate\Tests\Integration\Queue\JobChainingTest::class;$cases=[];
foreach($methods as$method){$assertions=[];(new$class)->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];}
$remaining=array_values(array_filter(get_class_methods($class),fn($method)=>str_starts_with($method,'test')&&!in_array($method,$methods,true)));
eval('namespace Illuminate\\Foundation\\Bus;function app($class){return \\Illuminate\\Container\\Container::getInstance()->make($class);}');
class ChainCommand implements \Illuminate\Contracts\Queue\ShouldQueue {use \Illuminate\Bus\Queueable;public function __construct(public string $id='first'){} }
function shape($job){return['id'=>$job instanceof \Illuminate\Queue\CallQueuedClosure?'closure':$job->id,'queue'=>$job->queue,'connection'=>$job->connection,'chainQueue'=>$job->chainQueue,'chainConnection'=>$job->chainConnection,'delay'=>$job->delay,'chained'=>array_map(fn($body)=>shape(unserialize($body)),$job->chained),'catchCount'=>count($job->chainCatchCallbacks??[])];}
class RecordingQueue extends \Illuminate\Support\Testing\Fakes\QueueFake {
 public function push($job,$data='',$queue=null){$GLOBALS['queued'][]=['method'=>'push','queue'=>$queue,'delay'=>null,'job'=>shape($job)];return'queued';}
 public function later($delay,$job,$data='',$queue=null){$GLOBALS['queued'][]=['method'=>'later','queue'=>$queue,'delay'=>$delay,'job'=>shape($job)];return'queued';}
}
function setup(){
 $queued=[];$GLOBALS['queued']=[];$GLOBALS['connections']=[];$container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($container);$queue=new RecordingQueue($container);
 $dispatcher=new \Illuminate\Bus\Dispatcher($container,function($connection)use($queue){$GLOBALS['connections'][]=$connection;return$queue;});$container->instance(\Illuminate\Contracts\Bus\Dispatcher::class,$dispatcher);return$container;
}
foreach([null,'','0','chain']as$setting)foreach([null,'','0','own']as$own){
 $container=setup();$head=(new ChainCommand)->onQueue($own)->onConnection($own);$head->chainQueue='old-chain';$head->chainConnection='old-chain';$head->chain([new ChainCommand('old')]);
 $chain=(new \Illuminate\Foundation\Bus\PendingChain($head,[new ChainCommand('tail')]))->onQueue($setting)->onConnection($setting)->catch(function($error){})->catch('strlen');
 $result=$chain->dispatch();$cases[]=['source'=>'dispatch-route-values','setting'=>$setting,'own'=>$own,'result'=>$result,'connections'=>$connections,'queued'=>$queued];
}
foreach([null,0,5]as$setting)foreach([null,0,2]as$own){
 $container=setup();$head=new ChainCommand;$head->delay=$own;$chain=(new \Illuminate\Foundation\Bus\PendingChain($head,[new ChainCommand('tail')]))->delay($setting);$result=$chain->dispatch();
 $cases[]=['source'=>'dispatch-delay-values','setting'=>$setting,'own'=>$own,'result'=>$result,'connections'=>$connections,'queued'=>$queued];
}
foreach(['object','class','closure']as$kind){$container=setup();$head=match($kind){'class'=>ChainCommand::class,'closure'=>function(){},default=>new ChainCommand};$chain=new \Illuminate\Foundation\Bus\PendingChain($head,[new ChainCommand('tail')]);$result=$kind==='class'?$chain->dispatch('constructed'):$chain->dispatch();$cases[]=['source'=>'dispatch-head-values','kind'=>$kind,'result'=>$result,'connections'=>$connections,'queued'=>$queued];}
foreach(['if','unless']as$mode)foreach([false,true,'closure-false','closure-true']as$input){
 $container=setup();$evaluations=0;$condition=is_string($input)?function()use(&$evaluations,$input){$evaluations++;return$input==='closure-true';}:$input;$chain=new \Illuminate\Foundation\Bus\PendingChain(new ChainCommand,[new ChainCommand('tail')]);$result=$mode==='if'?$chain->dispatchIf($condition):$chain->dispatchUnless($condition);
 $cases[]=['source'=>'dispatch-condition-values','mode'=>$mode,'condition'=>$input,'result'=>$result,'evaluations'=>$evaluations,'connections'=>$connections,'queued'=>$queued];
}
\Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication(null);\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'remainingMethods'=>$remaining,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
