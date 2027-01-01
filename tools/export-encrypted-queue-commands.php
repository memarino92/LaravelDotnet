<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['encrypted-queue-commands']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
require $argv[1].'/helpers.php';require $argv[1].'/InteractsWithUniqueJobs.php';require $argv[1].'/PendingDispatch.php';require $argv[1].'/Dispatchable.php';require $argv[1].'/PendingChain.php';
class Environment {
 private $capsule; public ?\Throwable $expectedException=null;
 protected function defineEnvironment($app){}
 protected function setUp():void {
  $app=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($app);$app->instance(\Illuminate\Contracts\Container\Container::class,$app);$app->instance(\Illuminate\Container\Container::class,$app);
  $app->instance('config',new \Illuminate\Config\Repository);
  $this->capsule=new \Illuminate\Database\Capsule\Manager($app);$this->capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$database=$this->capsule->getConnection();$app->instance('db',$this->capsule->getDatabaseManager());
  $database->getSchemaBuilder()->create('jobs',function($table){$table->increments('id');$table->string('queue');$table->longText('payload');$table->unsignedTinyInteger('attempts');$table->unsignedInteger('reserved_at')->nullable();$table->unsignedInteger('available_at');$table->unsignedInteger('created_at');});
  $this->defineEnvironment($app);$app['config']->set('queue.connections.database',['driver'=>'database','table'=>'jobs','queue'=>'default','retry_after'=>60]);
  $encrypter=new \Illuminate\Encryption\Encrypter($app['config']->get('app.key'),'aes-256-cbc');$app->instance('encrypter',$encrypter);$app->instance(\Illuminate\Contracts\Encryption\Encrypter::class,$encrypter);
  $events=new \Illuminate\Events\Dispatcher($app);$app->instance('events',$events);$app->instance(\Illuminate\Contracts\Events\Dispatcher::class,$events);
  $manager=new \Illuminate\Queue\QueueManager($app);$manager->addConnector('database',fn()=>new \Illuminate\Queue\Connectors\DatabaseConnector($this->capsule->getDatabaseManager()));$app->instance('queue',$manager);$app->instance(\Illuminate\Contracts\Queue\Factory::class,$manager);
  $dispatcher=new \Illuminate\Bus\Dispatcher($app,fn($name)=>$manager->connection($name));$app->instance('bus',$dispatcher);$app->instance(\Illuminate\Contracts\Bus\Dispatcher::class,$dispatcher);$app->instance(\Illuminate\Contracts\Bus\QueueingDispatcher::class,$dispatcher);
  \Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($app);
 }
 protected function tearDown():void {$this->capsule->getDatabaseManager()->purge();\Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication(null);\Illuminate\Container\Container::setInstance(null);}
 public function expectExceptionObject($exception){$this->expectedException=$exception;}
 public function assertNotEmpty($value){if(empty($value))throw new \RuntimeException('Original nonempty assertion failed.');$GLOBALS['assertions'][]=['notEmpty',true];}
 public function assertInstanceOf($type,$value){if(!$value instanceof $type)throw new \RuntimeException('Original instance assertion failed.');$GLOBALS['assertions'][]=['instanceOf',true];}
 public function assertTrue($value){if($value!==true)throw new \RuntimeException('Original true assertion failed.');$GLOBALS['assertions'][]=['true',true];}
}
class_alias(Environment::class,'Illuminate\Tests\Integration\Database\DatabaseTestCase');eval('namespace Illuminate\Foundation\Testing;trait DatabaseMigrations {}');require $argv[1].'/JobEncryptionTest.php';
$class=\Illuminate\Tests\Integration\Queue\JobEncryptionTest::class;$cases=[];
foreach(get_class_methods($class)as$method){
 if(!str_starts_with($method,'test'))continue;
 $assertions=[];$test=new$class;(new \ReflectionMethod($test,'setUp'))->invoke($test);
 try {
  $caught=null;try{$test->$method();}catch(\Throwable $error){$caught=$error;}
  if($test->expectedException){$expected=$test->expectedException;if(!$caught instanceof $expected||!str_contains($caught->getMessage(),$expected->getMessage()))throw new \RuntimeException('Original expected exception failed.',previous:$caught);$assertions[]=['exception','DecryptException',$caught->getMessage()];}
  elseif($caught)throw$caught;
  $cases[]=['source'=>$method,'assertions'=>$assertions];
 }finally{(new \ReflectionMethod($test,'tearDown'))->invoke($test);}
}
file_put_contents($argv[2],json_encode(['reference'=>'All original JobEncryptionTest methods unchanged with SQLite schema/container adapters; production dispatcher, queue, encrypter and queued handler; original PHPUnit-compatible assertions run before recording','remainingMethods'=>[],'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
