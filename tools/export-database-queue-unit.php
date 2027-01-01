<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['database-queue-unit']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class DatabaseUnitTrace {public static array $calls=[],$records=[],$locks=[];}
class DatabaseUnitPdoDouble extends \PDO {
    use SqsExpectations;
    public function __construct(){}
    public function getAttribute(int $attribute):mixed{$result=$this->boundary('getAttribute',func_get_args());DatabaseUnitTrace::$calls[]=['kind'=>'getAttribute','attribute'=>$attribute,'result'=>$result];return$result;}
}
class DatabaseUnitConnectionDouble extends \Illuminate\Database\Connection {
    use SqsExpectations;
    public function __construct(){}
    public function getPdo(){$result=$this->boundary('getPdo',func_get_args());DatabaseUnitTrace::$calls[]=['kind'=>'getPdo'];return$result;}
    public function getConfig($option=null){$result=$this->boundary('getConfig',func_get_args());DatabaseUnitTrace::$calls[]=['kind'=>'getConfig','option'=>$option,'result'=>$result];return$result;}
}
SqsDoubles::$factories[\PDO::class]=fn()=>new DatabaseUnitPdoDouble;
SqsDoubles::$factories[\Illuminate\Database\Connection::class]=fn()=>new DatabaseUnitConnectionDouble;
class ObservedDatabaseUnitQueue extends \Illuminate\Queue\DatabaseQueue {
    protected function buildDatabaseRecord($queue,$payload,$availableAt,$attempts=0){$result=parent::buildDatabaseRecord($queue,$payload,$availableAt,$attempts);DatabaseUnitTrace::$records[]=$result;return$result;}
    protected function getLockForPopping(){$result=parent::getLockForPopping();DatabaseUnitTrace::$locks[]=$result;return$result;}
}
class DatabaseUnitAssertions extends RetryAssertions {
    public ?string $expectedException=null;
    public function expectException($type){$this->expectedException=$type;}
    public function assertArrayHasKey($key,$array){if(!is_array($array)||!array_key_exists($key,$array))throw new \RuntimeException('Original database record key assertion failed.');RetryTrace::$assertions[]=['arrayHasKey',$key];}
}
$source=file_get_contents($argv[1].'/QueueDatabaseQueueUnitTest.php');
$source=str_replace('use Illuminate\\Queue\\DatabaseQueue;','use LaravelDotnetReference\\ObservedDatabaseUnitQueue as DatabaseQueue;',$source);
$source=str_replace('use PHPUnit\\Framework\\TestCase;','use LaravelDotnetReference\\DatabaseUnitAssertions as TestCase;',$source);
eval(substr($source,5));
$cases=[];$class=\Illuminate\Tests\Queue\QueueDatabaseQueueUnitTest::class;
foreach(get_class_methods($class)as$method){
    if(!str_starts_with($method,'test'))continue;
    DatabaseUnitTrace::$calls=[];DatabaseUnitTrace::$records=[];DatabaseUnitTrace::$locks=[];RetryTrace::$assertions=[];SqsDoubles::$created=[];
    \Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');\Illuminate\Support\Str::createUuidsUsing(fn()=>'00000000-0000-4000-8000-000000000001');
    try{
        $test=new$class;$caught=null;
        try{$test->$method();}catch(\Throwable $error){if(!$test->expectedException||!$error instanceof $test->expectedException)throw$error;$caught=['class'=>get_class($error),'message'=>$error->getMessage()];}
        if($test->expectedException&&!$caught)throw new \RuntimeException('Original expected exception was not thrown.');
        SqsDoubles::verifyAll();
        $cases[]=['source'=>$method,'exception'=>$caught,'calls'=>DatabaseUnitTrace::$calls,'records'=>DatabaseUnitTrace::$records,'locks'=>DatabaseUnitTrace::$locks,'assertions'=>RetryTrace::$assertions];
    }finally{\Illuminate\Support\Carbon::setTestNow();\Illuminate\Support\Str::createUuidsNormally();}
}
file_put_contents($argv[2],json_encode(['reference'=>'All four original QueueDatabaseQueueUnitTest methods execute without body changes. Import adapters observe actual production record/lock methods and supply expected-exception/key assertions. Invalid payload cases throw genuine production exceptions; the record case uses a real SQLite PDO connection. The cache case retains original configured PDO/connection boundaries and strict call counts, and invokes the real cached lock selector. Clock/UUID are fixed before original execution. No CLR encoding or non-SQLite backend behavior is inferred.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
