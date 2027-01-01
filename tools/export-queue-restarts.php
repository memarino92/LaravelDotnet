<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['queue-restarts']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class RestartStore extends \Illuminate\Cache\ArrayStore {
    public array $writes=[];public ?bool $result=null;public bool $fail=false;
    public function forever($key,$value){$this->writes[]=[$key,$value];if($this->fail)throw new \RuntimeException('cache unavailable');return$this->result??parent::forever($key,$value);}
}
class RestartPending {
    public function __construct(public int $code,public string $output){}
    public function expectsOutputToContain($text){if(!str_contains($this->output,$text))throw new \RuntimeException('Original output assertion failed.');return$this;}
    public function assertSuccessful(){if($this->code!==0)throw new \RuntimeException('Original success assertion failed.');return$this;}
    public function assertFailed(){if($this->code===0)throw new \RuntimeException('Original failure assertion failed.');return$this;}
}
class RestartTestHost extends RetryAssertions {
    public RestartStore $store;public \Illuminate\Cache\Repository $cache;public RetryReferenceApplication $app;public array $runs=[];
    public function __construct(){
        $this->store=new RestartStore;$this->cache=new \Illuminate\Cache\Repository($this->store);$this->app=new RetryReferenceApplication;$this->app->instance('cache',$this->cache);
        \Illuminate\Support\Facades\Facade::clearResolvedInstances();\Illuminate\Support\Facades\Facade::setFacadeApplication($this->app);
    }
    public function artisan($name){
        if($name!=='queue:restart')throw new \RuntimeException('Unexpected command.');
        $command=new \Illuminate\Queue\Console\RestartCommand($this->cache);$command->setLaravel($this->app);$output=new \Symfony\Component\Console\Output\BufferedOutput;
        $code=null;$failure=null;$enabled=\Illuminate\Queue\Worker::$restartable;
        try{$code=$command->run(new \Symfony\Component\Console\Input\ArrayInput([]),$output);}
        catch(\Throwable $error){$failure=$error->getMessage();throw$error;}
        finally{$this->runs[]=['enabled'=>$enabled,'timestamp'=>\Illuminate\Support\Carbon::now()->getTimestamp(),'exitCode'=>$code,'output'=>$output->fetch(),'error'=>$failure];}
        return new RestartPending($code,$this->runs[array_key_last($this->runs)]['output']);
    }
    public function assertNull($value){if($value!==null)throw new \RuntimeException('Original null assertion failed.');}
    public function assertNotNull($value){if($value===null)throw new \RuntimeException('Original nonnull assertion failed.');}
}
class_alias(RestartTestHost::class,'Orchestra\\Testbench\\TestCase');
require $argv[1].'/QueueRestartCommandTest.php';
\Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');
$cases=[];
foreach(get_class_methods(\Illuminate\Tests\Integration\Queue\QueueRestartCommandTest::class)as$method){
    if(!str_starts_with($method,'test'))continue;\Illuminate\Queue\Worker::$restartable=true;
    $test=new \Illuminate\Tests\Integration\Queue\QueueRestartCommandTest;$test->$method();
    $cases[]=['source'=>$method,'runs'=>$test->runs,'writes'=>$test->store->writes,'stored'=>$test->cache->get('illuminate:queue:restart')];
}
$policies=[];
foreach(['same-second','later-second','disabled-existing','false-write','write-failure']as$name){
    \Illuminate\Queue\Worker::$restartable=true;\Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');$test=new RestartTestHost;
    if($name==='disabled-existing'){$test->cache->forever('illuminate:queue:restart',123);$test->store->writes=[];\Illuminate\Queue\Worker::$restartable=false;}
    elseif($name==='false-write')$test->store->result=false;
    elseif($name==='write-failure')$test->store->fail=true;
    try{$test->artisan('queue:restart');if($name==='same-second'||$name==='later-second'){if($name==='later-second')\Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:01 UTC');$test->artisan('queue:restart');}}
    catch(\RuntimeException $error){if($name!=='write-failure')throw$error;}
    $policies[]=['name'=>$name,'runs'=>$test->runs,'writes'=>$test->store->writes,'stored'=>$test->cache->get('illuminate:queue:restart')];
}
\Illuminate\Queue\Worker::$restartable=true;\Illuminate\Support\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['reference'=>'Both original QueueRestartCommandTest integration methods execute unchanged through a Testbench adapter invoking the production RestartCommand with real Cache Repository/ArrayStore and facade. Five native policies observe repeated timestamps, disabled existing signals and false/throwing cache writes.','cases'=>$cases,'policies'=>$policies],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
