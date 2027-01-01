<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['worker-chains']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
require $argv[1].'/helpers.php';require $argv[1].'/InteractsWithUniqueJobs.php';require $argv[1].'/PendingDispatch.php';require $argv[1].'/Dispatchable.php';require $argv[1].'/PendingChain.php';
class Reporter implements \Illuminate\Contracts\Debug\ExceptionHandler {
 public array $errors=[];
 public function report(\Throwable $error){$this->errors[]=$error;}
 public function shouldReport(\Throwable $error){return true;}
 public function render($request,\Throwable $error){throw$error;}
 public function renderForConsole($output,\Throwable $error){throw$error;}
}
class Environment {
 protected $container;private array $destroy=[];private array $created=[];private $capsule;
 protected function afterApplicationCreated($callback){$this->created[]=$callback;}
 protected function beforeApplicationDestroyed($callback){$this->destroy[]=$callback;}
 protected function setUp():void {
  $app=$this->container=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($app);$app->instance(\Illuminate\Contracts\Container\Container::class,$app);$app->instance(\Illuminate\Container\Container::class,$app);
  $events=new \Illuminate\Events\Dispatcher($app);$app->instance('events',$events);$app->instance(\Illuminate\Contracts\Events\Dispatcher::class,$events);
  $this->capsule=new \Illuminate\Database\Capsule\Manager($app);$this->capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$database=$this->capsule->getConnection();
  $database->getSchemaBuilder()->create('jobs',function($table){$table->increments('id');$table->string('queue');$table->longText('payload');$table->unsignedTinyInteger('attempts');$table->unsignedInteger('reserved_at')->nullable();$table->unsignedInteger('available_at');$table->unsignedInteger('created_at');});
  $database->getSchemaBuilder()->create('job_batches',function($table){$table->string('id')->primary();$table->string('name');$table->integer('total_jobs');$table->integer('pending_jobs');$table->integer('failed_jobs');$table->longText('failed_job_ids');$table->mediumText('options')->nullable();$table->integer('cancelled_at')->nullable();$table->integer('created_at');$table->integer('finished_at')->nullable();});
  $app['config']['queue.default']='database';foreach(['database'=>['driver'=>'database','table'=>'jobs','queue'=>'default','retry_after'=>60],'sync1'=>['driver'=>'sync'],'sync2'=>['driver'=>'sync']]as$name=>$config)$app['config']['queue.connections.'.$name]=$config;
  $manager=new \Illuminate\Queue\QueueManager($app);$manager->addConnector('database',fn()=>new \Illuminate\Queue\Connectors\DatabaseConnector($this->capsule->getDatabaseManager()));$manager->addConnector('sync',fn()=>new \Illuminate\Queue\Connectors\SyncConnector);
  $app->instance(\Illuminate\Bus\BatchRepository::class,new \Illuminate\Bus\DatabaseBatchRepository(new \Illuminate\Bus\BatchFactory($manager),$database,'job_batches'));
  $app->instance('queue',$manager);$app->instance(\Illuminate\Contracts\Queue\Factory::class,$manager);
  $dispatcher=new \Illuminate\Bus\Dispatcher($app,fn($name)=>$manager->connection($name));$app->instance('bus',$dispatcher);$app->instance(\Illuminate\Contracts\Bus\Dispatcher::class,$dispatcher);$app->instance(\Illuminate\Contracts\Bus\QueueingDispatcher::class,$dispatcher);
  $app->instance(\Illuminate\Contracts\Debug\ExceptionHandler::class,new Reporter);
  \Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($app);
  foreach($this->created as$callback)$callback();
 }
 public function tearDown():void {foreach($this->destroy as$callback)$callback();$this->capsule->getDatabaseManager()->purge();\Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication(null);\Illuminate\Container\Container::setInstance(null);}
 protected function runQueueWorkerCommand($options){
  $queue=$options['--queue']??'default';unset($options['--queue']);if($options!==['--stop-when-empty'=>true])throw new \RuntimeException('Unsupported worker CLI adapter options.');
  $worker=new \Illuminate\Queue\Worker($this->container['queue'],$this->container['events'],$this->container[\Illuminate\Contracts\Debug\ExceptionHandler::class],fn()=>false);
  $worker->daemon('database',$queue,new \Illuminate\Queue\WorkerOptions(memory:0,sleep:0,stopWhenEmpty:true));
  if($this->container[\Illuminate\Contracts\Debug\ExceptionHandler::class]->errors)throw new \RuntimeException('Unexpected worker failure.',previous:$this->container[\Illuminate\Contracts\Debug\ExceptionHandler::class]->errors[0]);
 }
 protected function getQueueDriver(){return'database';}
 public function assertEquals($expected,$actual){if($expected!=$actual)throw new \RuntimeException('Original equality assertion failed.');$GLOBALS['assertions'][]=['equals',$actual];}
 public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Original true assertion failed.');$GLOBALS['assertions'][]=['true',true];}
 public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Original false assertion failed.');$GLOBALS['assertions'][]=['false',false];}
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original same assertion failed.');$GLOBALS['assertions'][]=['same',$actual];}
 public function assertNull($actual){if($actual!==null)throw new \RuntimeException('Original null assertion failed.');$GLOBALS['assertions'][]=['null',true];}
 public function assertNotNull($actual){if($actual===null)throw new \RuntimeException('Original not-null assertion failed.');$GLOBALS['assertions'][]=['notNull',true];}
 public function assertCount($expected,$actual){if(count($actual)!==$expected)throw new \RuntimeException('Original count assertion failed.');$GLOBALS['assertions'][]=['count',count($actual)];}
}
class_alias(Environment::class,'Illuminate\Tests\Integration\Queue\QueueTestCase');eval('namespace Illuminate\Foundation\Testing;trait DatabaseMigrations {}');require $argv[1].'/JobChainingTest.php';
$selected=['testChainJobsCanBePrependedBatch','testChainJobsCanBeAppendedBatch','testBatchCanBeAddedToChain','testBatchInChainUsesCorrectQueue','testDynamicBatchCanBeAddedToChain','testChainBatchChain','testChainBatchChainBatch','testBatchCatchCallbacks','testChainBatchFailureAllowed','testChainBatchFailureNotAllowed','testCatchCallbackIsCalledOnFailure','testJobsCanBeChainedOnSuccess','testJobsCanBeChainedOnSuccessUsingPendingChain','testJobsCanBeChainedOnSuccessUsingBusFacade','testJobsCanBeChainedOnSuccessUsingBusFacadeAsArguments','testJobsChainedOnExplicitDelete','testJobsCanBeChainedOnSuccessWithSeveralJobs','testJobsCanBeChainedOnSuccessUsingHelper','testJobsCanBeChainedViaQueue','testSecondJobIsNotFiredIfFirstFailed','testSecondJobIsNotFiredIfFirstReleased','testThirdJobIsNotFiredIfSecondFails','testChainJobsUseSameConfig','testChainJobsUseOwnConfig','testChainJobsUseDefaultConfig','testChainJobRemovesFalsy','testChainJobsCanBePrepended','testChainJobsCanBePrependedWithoutExistingChain','testChainJobsCanBeAppended','testChainJobsCanBeAppendedWithoutExistingChain','testJobsAreChainedWhenDispatchIfIsTrue','testJobsAreNotChainedWhenDispatchIfIsFalse','testJobsAreChainedWhenDispatchUnlessIsFalse','testJobsAreNotChainedWhenDispatchUnlessIsTrue'];
$batches=array_slice($selected,0,10);
$class=\Illuminate\Tests\Integration\Queue\JobChainingTest::class;$cases=[];
foreach($selected as$method){$assertions=[];$test=new$class;(new \ReflectionMethod($class,'setUp'))->invoke($test);try{$test->$method();$case=['source'=>$method,'assertions'=>$assertions];if(in_array($method,$batches,true))$case['phase']='batches';$cases[]=$case;}finally{$test->tearDown();}}
$remaining=array_values(array_filter(get_class_methods($class),fn($method)=>str_starts_with($method,'test')&&!in_array($method,$selected,true)));
file_put_contents($argv[2],json_encode(['reference'=>'Original integration methods; SQLite schema/application/CLI setup adapter; production queue, dispatcher and daemon worker; original assertions execute before recording','remainingMethods'=>$remaining,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
