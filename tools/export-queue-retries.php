<?php
namespace LaravelDotnetReference;
$deferredQueueReplay=true;
require __DIR__.'/export-deferred-completion.php';
require $argv[1].'/Application.php';
require __DIR__.'/sqs-boundary-doubles.php';
foreach($manifest['fixtures']['queue-retries']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
eval('namespace JMac\\Testing\\Integrations\\PHPUnit; trait VerifiesDoubles {}');
class RetryTrace {
    public static array $calls=[],$runs=[],$assertions=[];
    public static function record($kind,$arguments) { self::$calls[]=['kind'=>$kind,'arguments'=>$arguments]; }
}
class RetryProviderDouble extends \Illuminate\Queue\Failed\NullFailedJobProvider {
    use SqsExpectations;
    public function find($id) { $result=$this->boundary('find',func_get_args());RetryTrace::record('find',[$id,is_object($result)?get_class($result):null]);return $result; }
    public function forget($id) { RetryTrace::record('forget',func_get_args());return $this->boundary('forget',func_get_args()); }
    public function ids($queue=null) { RetryTrace::record('ids',func_get_args());return $this->boundary('ids',func_get_args()); }
    public function all() { RetryTrace::record('all',[]);return $this->boundary('all',[]); }
}
class RetryQueueDouble extends \Illuminate\Queue\NullQueue {
    use SqsExpectations;
    public function pushRaw($payload,$queue=null,array $options=[]) { RetryTrace::record('pushRaw',func_get_args());return $this->boundary('pushRaw',func_get_args()); }
}
class RetrySqsDouble extends \Illuminate\Queue\SqsQueue {
    use SqsExpectations;
    public function __construct() {}
    public function pushRaw($payload,$queue=null,array $options=[]) { RetryTrace::record('pushRaw',func_get_args());return $this->boundary('pushRaw',func_get_args()); }
    public function getQueueableOptions($job,$queue,$payload,$delay=null):array { RetryTrace::record('getQueueableOptions',func_get_args());return $this->boundary('getQueueableOptions',func_get_args()); }
}
class RetryManagerDouble extends \Illuminate\Queue\QueueManager {
    use SqsExpectations;
    public function __construct() {}
    public function connection($name=null) { RetryTrace::record('connection',func_get_args());return $this->boundary('connection',func_get_args()); }
}
class RetryEventsDouble extends SqsEventsDouble {
    public function dispatch($event,$payload=[],$halt=false) { RetryTrace::record('event',[$event]);return parent::dispatch(...func_get_args()); }
}
SqsDoubles::$factories=[
    \Illuminate\Queue\Failed\FailedJobProviderInterface::class=>fn()=>new RetryProviderDouble,
    \Illuminate\Contracts\Queue\Queue::class=>fn()=>new RetryQueueDouble,
    \Illuminate\Queue\SqsQueue::class=>fn()=>new RetrySqsDouble,
    \Illuminate\Queue\QueueManager::class=>fn()=>new RetryManagerDouble,
    \Illuminate\Contracts\Events\Dispatcher::class=>fn()=>new RetryEventsDouble,
];
class RetryAssertions {
    private function canonicalJson($text) {
        $canonical=function($value)use(&$canonical){if(is_object($value)){$properties=get_object_vars($value);ksort($properties,SORT_STRING);return(object)array_map($canonical,$properties);}return is_array($value)?array_map($canonical,$value):$value;};
        return json_encode($canonical(json_decode($text,flags:JSON_THROW_ON_ERROR)),JSON_THROW_ON_ERROR);
    }
    public function assertJson($actual) { json_decode($actual,flags:JSON_THROW_ON_ERROR);RetryTrace::$assertions[]=['json']; }
    public function assertJsonStringEqualsJsonString($expected,$actual) { if($this->canonicalJson($expected)!==$this->canonicalJson($actual))throw new \RuntimeException('Original JSON equality assertion failed.');RetryTrace::$assertions[]=['jsonEquals',json_decode($actual,flags:JSON_THROW_ON_ERROR)]; }
    public function assertSame($expected,$actual) { if($expected!==$actual)throw new \RuntimeException('Original assertSame failed.');RetryTrace::$assertions[]=['same',$actual]; }
    public function assertTrue($actual) { if($actual!==true)throw new \RuntimeException('Original assertTrue failed.');RetryTrace::$assertions[]=['true',$actual]; }
    public function assertCount($expected,$actual) { if(count($actual)!==$expected)throw new \RuntimeException('Original assertCount failed.');RetryTrace::$assertions[]=['count',$expected]; }
    public function assertInstanceOf($expected,$actual) { if(!$actual instanceof $expected)throw new \RuntimeException('Original instance assertion failed.');RetryTrace::$assertions[]=['instance',class_basename($actual)]; }
    public function assertStringContainsString($needle,$actual) { if(!str_contains($actual,$needle))throw new \RuntimeException('Original contains assertion failed: '.$needle);RetryTrace::$assertions[]=['contains',$needle]; }
    public function assertStringNotContainsString($needle,$actual) { if(str_contains($actual,$needle))throw new \RuntimeException('Original not-contains assertion failed: '.$needle);RetryTrace::$assertions[]=['notContains',$needle]; }
    public function assertMatchesRegularExpression($pattern,$actual) { if(preg_match($pattern,$actual)!==1)throw new \RuntimeException('Original output regex assertion failed.');RetryTrace::$assertions[]=['regex',$pattern]; }
    public function fail($message) { throw new \RuntimeException('Original failure: '.$message); }
}
class_alias(RetryAssertions::class,'PHPUnit\Framework\TestCase');
class RetryReferenceApplication extends \Illuminate\Foundation\Application {
    public function __construct() {
        static::setInstance($this);$this->instance('app',$this);
        $this->instance(\Illuminate\Container\Container::class,$this);
        $this->instance(\Illuminate\Contracts\Container\Container::class,$this);
    }
}
class ObservedRetryCommand extends \Illuminate\Queue\Console\RetryCommand {
    public function selectedIdsForProbe(array $ranges):array {
        $this->input=new \Symfony\Component\Console\Input\ArrayInput(['--range'=>$ranges]);$this->input->bind($this->getDefinition());
        return $this->getJobIds();
    }
    public function run(\Symfony\Component\Console\Input\InputInterface $input,\Symfony\Component\Console\Output\OutputInterface $output):int {
        $failure=null;
        try { return parent::run($input,$output); }
        catch(\Throwable $error) { $failure=['class'=>get_class($error),'message'=>$error->getMessage()];throw $error; }
        finally {
            $text=$output->fetch();$output->write($text,false,\Symfony\Component\Console\Output\OutputInterface::OUTPUT_RAW);
            $normalized=preg_replace('/\b[0-9]+(?:\.[0-9]+)?(?:ms|s)\b/','<duration>',$text);
            $normalized=preg_replace('/\.{3,}(?= <duration>)/','...',$normalized);
            RetryTrace::$runs[]=['ids'=>$input->getArgument('id'),'queue'=>$input->getOption('queue'),'ranges'=>$input->getOption('range'),'output'=>$normalized,'error'=>$failure];
        }
    }
}
if($batchRetryReplay??false)return;
$source=file_get_contents($argv[1].'/QueueRetryCommandTest.php');
// Instrument only command construction; the original test methods and assertions remain intact.
$source=str_replace('use Illuminate\\Queue\\Console\\RetryCommand;','use LaravelDotnetReference\\ObservedRetryCommand as RetryCommand;',$source);
$source=str_replace('use Illuminate\\Foundation\\Application;','use LaravelDotnetReference\\RetryReferenceApplication as Application;',$source);
eval(substr($source,5));
function retryNative($value) {
    if(is_string($value)&&str_starts_with($value,'{')) {
        $decoded=json_decode($value,true);
        if(is_array($decoded)&&isset($decoded['data']['command'])) {
            $body=$decoded['data']['command'];
            // Disallow every class: inspect inert serialized fields without autoload,
            // model restoration or invoking __unserialize hooks a second time.
            $state=is_string($body)&&str_starts_with($body,'O:')?(array)unserialize($body,['allowed_classes'=>false]):[];
            $decoded['data']['command']=['serializedClass'=>$decoded['data']['commandName']??null,'state'=>retryNative($state)];return ['payload'=>$decoded];
        }
    }
    if(is_object($value))return ['class'=>get_class($value),'properties'=>retryNative(get_object_vars($value))];
    if(is_array($value))return array_map(retryNative(...),$value);
    return $value;
}
$cases=[];$class=\Illuminate\Tests\Queue\QueueRetryCommandTest::class;
foreach(get_class_methods($class)as$method) {
    if(!str_starts_with($method,'test'))continue;
    RetryTrace::$calls=[];RetryTrace::$runs=[];RetryTrace::$assertions=[];SqsDoubles::$created=[];
    \Illuminate\Support\Carbon::setTestNow('2020-02-29T12:34:56+00:00');
    $test=new$class;$test->$method();SqsDoubles::verifyAll();
    $cases[]=['source'=>$method,'runs'=>RetryTrace::$runs,'calls'=>retryNative(RetryTrace::$calls),'assertions'=>RetryTrace::$assertions];
}
\Illuminate\Support\Carbon::setTestNow();
$ranges=[];foreach([['1-3'],['9-7'],['01-03'],['1-12'],['0-2'],['1-3','03-01'],['invalid','3.0-4','-1-2','10-12']]as$input)$ranges[]=['input'=>$input,'ids'=>(new ObservedRetryCommand)->selectedIdsForProbe($input)];
file_put_contents($argv[2],json_encode(['reference'=>'All 32 original QueueRetryCommandTest methods; native command extends run for input/output observation and exposes selected IDs for supplemental range probes. Application adapter bypasses environment bootstrap. Configured service boundaries validate original arguments/call counts, assertions run before volatile duration/padding and serialized command normalization. Lazy inputs are never enumerated by the recorder.','cases'=>$cases,'ranges'=>$ranges],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
