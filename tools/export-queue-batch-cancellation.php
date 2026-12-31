<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-batch-cancellation']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class Assertions {
 public $app;public function __construct(){$this->app=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($this->app);}
 public function assertEquals($expected,$actual){if($expected!=$actual)throw new \RuntimeException('Original cancellation assertion failed.');}
}
class_alias(Assertions::class,'Orchestra\Testbench\TestCase');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
class Expectation {public function __construct(private RecordingJob $job,private string $method){} public function returns($value){$this->job->values[$this->method]=$value;return$this;}}
class RecordingJob extends \Illuminate\Queue\Jobs\FakeJob {
 public array $required=[],$calls=[],$values=[];
 public function expects($method){$this->required[$method]=true;return new Expectation($this,$method);}
 public function allows($method){return new Expectation($this,$method);}
 private function record($method){$this->calls[$method]=($this->calls[$method]??0)+1;return$this->values[$method]??null;}
 public function uuid(){return$this->record('uuid');}public function hasFailed(){return$this->record('hasFailed');}
 public function isReleased(){return$this->record('isReleased');}public function isDeletedOrReleased(){return$this->record('isDeletedOrReleased');}
 public function delete(){$this->record('delete');parent::delete();}
 public function verify(){foreach($this->required as$method=>$_)if(($this->calls[$method]??0)!==1)throw new \RuntimeException('Unmet original job expectation: '.$method);}
}
class Double {public static function for($class){if($class!==\Illuminate\Contracts\Queue\Job::class)throw new \RuntimeException('Unexpected double.');return new RecordingJob;}}
class_alias(Double::class,'JMac\Testing\Double');
class ObservedHandler extends \Illuminate\Queue\CallQueuedHandler {
 public function call($job,$data){$command=unserialize($data['command']);parent::call($job,$data);$job->verify();$GLOBALS['events'][]=['cancelled'=>$command->batch()->cancelled(),'handled'=>$command::$handled,'deleted'=>$job->isDeleted(),'released'=>false,'failed'=>false];}
}
$source=str_replace('use Illuminate\Queue\CallQueuedHandler;','use LaravelDotnetReference\ObservedHandler as CallQueuedHandler;',file_get_contents($argv[1].'/SkipIfBatchCancelledTest.php'));
file_put_contents($argv[1].'/Replay.php',$source);require $argv[1].'/Replay.php';
\Carbon\CarbonImmutable::setTestNow('2026-01-31T12:00:00Z');$events=[];
(new \Illuminate\Tests\Integration\Queue\SkipIfBatchCancelledTest)->testJobsAreSkippedOnceBatchIsCancelled();
$cases=[['source'=>'testJobsAreSkippedOnceBatchIsCancelled','events'=>$events]];
foreach(['plain','missing','active','finished','cancelled','both','throw']as$kind){
 $batch=$kind==='missing'?null:new \Illuminate\Support\Testing\Fakes\BatchFake('batch','',0,0,0,[],[],\Carbon\CarbonImmutable::now(),finishedAt:in_array($kind,['finished','both'])?\Carbon\CarbonImmutable::now():null,cancelledAt:in_array($kind,['cancelled','both'])?\Carbon\CarbonImmutable::now():null);
 $command=$kind==='plain'?new \stdClass:new class($batch,$kind){public function __construct(public $value,public $kind){}public function batch(){if($this->kind==='throw')throw new \LogicException('lookup');return$this->value;}};
 $calls=0;$result=null;$error=null;try{$result=(new \Illuminate\Queue\Middleware\SkipIfBatchCancelled)->handle($command,function($value)use(&$calls,$command){if($value!==$command)throw new \RuntimeException('Wrong receiver.');$calls++;return 42;});}catch(\LogicException $e){$error=$e->getMessage();}
 $cases[]=['source'=>'stage-values','kind'=>$kind,'nextCalls'=>$calls,'result'=>$result,'error'=>$error];
}
\Carbon\CarbonImmutable::setTestNow();\Illuminate\Container\Container::setInstance(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>['testJobsAreSkippedOnceBatchIsCancelled'],'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
