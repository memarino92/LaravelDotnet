<?php
namespace LaravelDotnetReference;

// Keep native queue/SDK behavior; adapt only the test's explicitly configured service boundaries.
class SqsArgument {
 public function __construct(private \Closure $predicate){}
 public function matches($value){return($this->predicate)($value);}
 public static function type($type){return new self(fn($value)=>match($type){'string'=>is_string($value),'array'=>is_array($value),'callable'=>is_callable($value),default=>$value instanceof $type});}
 public static function satisfies($predicate){return new self($predicate);}
 public static function any(){return new self(fn($value)=>true);}
 public static function none(){return new SqsNoArguments;}
}
class SqsNoArguments {}
class_alias(SqsArgument::class,'JMac\Testing\Matching\Argument');
class SqsExpectation {
 public ?array $arguments=null;public mixed $result=null;public ?\Closure $resolver=null;public ?int $remaining=1;
 public ?\Throwable $error=null;
 public function with(...$arguments){$this->arguments=$arguments;return$this;}
 public function returns($value){$this->result=$value;return$this;}
 public function resolves($callback){$this->resolver=$callback;return$this;}
 public function throws(\Throwable $error){$this->error=$error;return$this;}
 public function times($count){$this->remaining=$count;return$this;}
 public function never(){return$this->times(0);}
 public function matches($arguments){if($this->arguments===null)return true;if(count($this->arguments)===1&&$this->arguments[0] instanceof SqsNoArguments)return$arguments===[];if(count($this->arguments)!==count($arguments))return false;foreach($this->arguments as$i=>$value)if($value instanceof SqsArgument?!$value->matches($arguments[$i]):$value!==$arguments[$i])return false;return true;}
}
class SqsReceived {
 private SqsExpectation $matcher;
 public function __construct(private object $target,private string $method){$this->matcher=new SqsExpectation;}
 public function with(...$arguments){$this->matcher->with(...$arguments);return$this;}
 public function times($count){if($this->target->callsMatching($this->method,$this->matcher)!==$count)throw new \RuntimeException('Native SQS received-call assertion failed: '.$this->method);return$this;}
}
trait SqsExpectations {
 private array $expectations=[];private array $history=[];
 public function expects($method){return$this->expectations[$method][]=new SqsExpectation;}
 public function allows($method){$item=$this->expects($method);$item->remaining=null;return$item;}
 public function received($method){return new SqsReceived($this,$method);}
 public function callsMatching($method,$matcher){return count(array_filter($this->history[$method]??[],fn($args)=>$matcher->matches($args)));}
 protected function boundary($method,$arguments,$fallback=null){
  $this->history[$method][]=$arguments;$matched=false;
  foreach($this->expectations[$method]??[]as$item){if(!$item->matches($arguments))continue;$matched=true;if($item->remaining===0)continue;if($item->remaining!==null)$item->remaining--;if($item->error)throw$item->error;return$item->resolver?($item->resolver)(...$arguments):$item->result;}
  if($matched||$fallback===null)throw new \RuntimeException('Unexpected native SQS service-boundary call: '.$method);
  return$fallback();
 }
 public function verify(){foreach($this->expectations as$method=>$items)foreach($items as$item)if($item->remaining!==null&&$item->remaining!==0)throw new \RuntimeException('Missing native SQS service-boundary call: '.$method);}
}
class SqsContainerDouble extends \Illuminate\Container\Container {
 use SqsExpectations;
 public function instance($abstract=null,$instance=null){return func_num_args()===0?$this:parent::instance($abstract,$instance);}
 public function bound($abstract){return$this->boundary('bound',func_get_args(),fn()=>parent::bound($abstract));}
 public function make($abstract,$parameters=[]){return$this->boundary('make',func_get_args(),fn()=>parent::make($abstract,$parameters));}
 public function offsetGet($key):mixed{return$this->boundary('offsetGet',func_get_args(),fn()=>parent::offsetGet($key));}
}
class SqsTransactionsDouble extends \Illuminate\Database\DatabaseTransactionsManager {
 use SqsExpectations;
 public function addCallback($callback){return$this->boundary('addCallback',func_get_args());}
 public function addCallbackForRollback($callback){return$this->boundary('addCallbackForRollback',func_get_args());}
}
class SqsCacheDouble extends \Illuminate\Cache\Repository {
 use SqsExpectations;public function __construct(){parent::__construct(new \Illuminate\Cache\ArrayStore);}
 public function put($key,$value,$ttl=null){return$this->boundary('put',func_get_args());}
 public function get($key,$default=null):mixed{return$this->boundary('get',func_get_args());}
 public function forget($key){return$this->boundary('forget',func_get_args());}
}
class SqsCacheFactoryDouble implements \Illuminate\Contracts\Cache\Factory {
 use SqsExpectations;public function store($name=null){return$this->boundary('store',func_get_args());}
}
class SqsEventsDouble extends \Illuminate\Events\Dispatcher {
 use SqsExpectations;public function dispatch($event,$payload=[],$halt=false){return$this->boundary('dispatch',func_get_args());}
}
class SqsDoubles {
 public static array $created=[];
 public static array $factories=[];
 public static function for($class,$override=false){$double=isset(self::$factories[$class])?(self::$factories[$class])():match($class){\Illuminate\Container\Container::class=>new SqsContainerDouble,\Illuminate\Database\DatabaseTransactionsManager::class=>new SqsTransactionsDouble,\Illuminate\Contracts\Cache\Repository::class=>new SqsCacheDouble,\Illuminate\Contracts\Cache\Factory::class=>new SqsCacheFactoryDouble,\Illuminate\Contracts\Events\Dispatcher::class=>new SqsEventsDouble,default=>throw new \RuntimeException('Unsupported native SQS boundary type: '.$class)};self::$created[]=$double;return$double;}
 public static function verifyAll(){foreach(self::$created as$double)$double->verify();}
}
class_alias(SqsDoubles::class,'JMac\Testing\Double');
