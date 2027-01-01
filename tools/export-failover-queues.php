<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['failover-queues']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);

class Assertions {
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original assertSame failed.');$GLOBALS['assertions'][]=['same',$actual];}
 public function assertCount($expected,$actual){if(count($actual)!==$expected)throw new \RuntimeException('Original assertCount failed.');$GLOBALS['assertions'][]=['count',count($actual)];}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');
eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
class TypeArgument {public function __construct(public string $type){}}
class Argument {public static function type($type){return new TypeArgument($type);}}
class_alias(Argument::class,'JMac\Testing\Matching\Argument');
class Expectation {
 public ?array $arguments=null;public mixed $result=null;public ?\Closure $callback=null;public int $remaining=1;
 public function with(...$args){$this->arguments=$args;return$this;}
 public function times($count){$this->remaining=$count;return$this;}
 public function returns($value){$this->result=$value;return$this;}
 public function resolves($callback){$this->callback=$callback;return$this;}
}
trait Expectations {
 private array $expected=[];
 public function expects($method){if(!in_array($method,$this->allowed(),true))throw new \RuntimeException('Unsupported expectation.');return$this->expected[$method][]=new Expectation;}
 protected function invokeExpected($method,$args){
  foreach($this->expected[$method]??[]as$expectation){
   if(!$expectation->remaining)continue;
   if($expectation->arguments!==null){if(count($args)!==count($expectation->arguments))throw new \RuntimeException('Argument count mismatch.');foreach($args as$i=>$arg){$value=$expectation->arguments[$i];if($value instanceof TypeArgument?!($arg instanceof $value->type):$arg!==$value)throw new \RuntimeException('Argument mismatch.');}}
   $expectation->remaining--;return$expectation->callback?($expectation->callback)(...$args):$expectation->result;
  }
  throw new \RuntimeException('Unexpected double call: '.$method);
 }
 public function verify(){foreach($this->expected as$list)foreach($list as$item)if($item->remaining)throw new \RuntimeException('Missing expected call.');}
}
class ManagerDouble extends \Illuminate\Queue\QueueManager {
 use Expectations;public function __construct(){}protected function allowed(){return['connection'];}
 public function connection($name=null){return$this->invokeExpected('connection',func_get_args());}
}
class QueueDouble extends \Illuminate\Queue\SyncQueue {
 use Expectations;protected function allowed(){return['push','later'];}
 public function push($job,$data='',$queue=null){return$this->invokeExpected('push',func_get_args());}
 public function later($delay,$job,$data='',$queue=null){return$this->invokeExpected('later',func_get_args());}
}
class Double {
 public static array $created=[];
 public static function for($type){$double=match($type){\Illuminate\Queue\QueueManager::class=>new ManagerDouble,\Illuminate\Contracts\Queue\Queue::class=>new QueueDouble,default=>throw new \RuntimeException('Unsupported double type.')};self::$created[]=$double;return$double;}
}
class_alias(Double::class,'JMac\Testing\Double');
require $argv[1].'/FailoverQueueTest.php';
$cases=[];
foreach(get_class_methods(\Illuminate\Tests\Queue\FailoverQueueTest::class)as$method){
 if(!str_starts_with($method,'test_'))continue;
 Double::$created=[];$assertions=[];$test=new \Illuminate\Tests\Queue\FailoverQueueTest;$test->$method();foreach(Double::$created as$double)$double->verify();
 $cases[]=['source'=>$method,'assertions'=>$assertions];(new \ReflectionMethod($test,'tearDown'))->invoke($test);
}
file_put_contents($argv[2],json_encode(['reference'=>'All original FailoverQueueTest methods unchanged, production FailoverQueue and Dispatcher with strict manager/submission expectation adapters','remainingMethods'=>[],'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
