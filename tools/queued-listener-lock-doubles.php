<?php
namespace LaravelDotnetReference;

// Strict cache/lock/submission boundaries for original queued-listener cases.
class ListenerArgument {
 public function __construct(private \Closure $predicate){}
 public function matches($value){return($this->predicate)($value);}
 public static function type($type){return new self(fn($value)=>$value instanceof $type);}
 public static function satisfies($predicate){return new self($predicate);}
}
class_alias(ListenerArgument::class,'JMac\Testing\Matching\Argument');
class ListenerOnce {}
class ListenerMethodExpectation {
 public function __construct(private object $target){}
 public function method($name){return$this->target->expects($name);}
}
class ListenerLockExpectation {
 public ?array $arguments=null;public mixed $result=null;public int $remaining=1;
 public function with(...$arguments){$this->arguments=$arguments;return$this;}
 public function returns($result){$this->result=$result;return$this;}
 public function never(){$this->remaining=0;return$this;}
 public function times($count){$this->remaining=$count;return$this;}
 public function ordered(){return$this;} // Invocation consumes each method's configured expectations in order.
 public function willReturn($result){return$this->returns($result);}
}
trait ListenerLockExpectations {
 private array $expectations=[];
 public function expects($method){if($method instanceof ListenerOnce)return new ListenerMethodExpectation($this);if(!in_array($method,$this->allowed(),true))throw new \RuntimeException('Unsupported listener lock expectation.');return$this->expectations[$method][]=new ListenerLockExpectation;}
 protected function expected($method,$arguments){
  foreach($this->expectations[$method]??[]as$item){if(!$item->remaining)continue;if($item->arguments!==null){if(count($item->arguments)!==count($arguments))throw new \RuntimeException('Listener argument count mismatch: '.$method);foreach($item->arguments as$i=>$expected)if($expected instanceof ListenerArgument?!$expected->matches($arguments[$i]):$expected!==$arguments[$i])throw new \RuntimeException('Listener argument mismatch: '.$method);}$item->remaining--;return$item->result;}
  throw new \RuntimeException('Unexpected listener lock call: '.$method);
 }
 public function verify(){foreach($this->expectations as$list)foreach($list as$item)if($item->remaining)throw new \RuntimeException('Missing listener lock call.');}
}
class ListenerCacheDouble extends \Illuminate\Cache\Repository implements \Illuminate\Contracts\Cache\LockProvider {
 use ListenerLockExpectations;
 public function __construct(){parent::__construct(new \Illuminate\Cache\ArrayStore);}
 protected function allowed(){return['lock','getStore','restoreLock','put'];}
 public function lock($name,$seconds=0,$owner=null){return$this->expected('lock',func_get_args());}
 public function restoreLock($name,$owner){return$this->expected('restoreLock',func_get_args());}
 public function getStore(){return$this->expected('getStore',func_get_args());}
 public function put($key,$value,$ttl=null){return$this->expected('put',func_get_args());}
}
class ListenerLockDouble extends \Illuminate\Cache\ArrayLock {
 use ListenerLockExpectations;
 public function __construct(){parent::__construct(new \Illuminate\Cache\ArrayStore,'reference',0,'unique-lock-owner');}
 protected function allowed(){return['get','owner','forceRelease'];}
 public function get($callback=null){return$this->expected('get',func_get_args());}
 public function owner(){return$this->expected('owner',func_get_args());}
 public function forceRelease(){return$this->expected('forceRelease',func_get_args());}
}
class ListenerLockDoubles {
 public static array $created=[];
 public static function for(...$types){
  if($types===[\Illuminate\Contracts\Cache\LockProvider::class])return new \Illuminate\Cache\ArrayStore;
  $double=match($types){[\Illuminate\Contracts\Cache\Repository::class,\Illuminate\Contracts\Cache\LockProvider::class]=>new ListenerCacheDouble,[\Illuminate\Contracts\Cache\Lock::class]=>new ListenerLockDouble,[\Illuminate\Contracts\Queue\Queue::class]=>new ListenerQueueDouble,[\Illuminate\Contracts\Queue\Factory::class],[\Illuminate\Queue\QueueManager::class]=>new ListenerFactoryDouble,default=>throw new \RuntimeException('Unsupported listener double type.')};self::$created[]=$double;return$double;
 }
}
class ListenerQueueDouble extends \Illuminate\Queue\SyncQueue {
 use ListenerLockExpectations;protected function allowed(){return['pushOn','laterOn'];}
 public function pushOn($queue,$job,$data=''){return$this->expected('pushOn',func_get_args());}
 public function laterOn($queue,$delay,$job,$data=''){return$this->expected('laterOn',func_get_args());}
}
class ListenerFactoryDouble extends \Illuminate\Queue\QueueManager {
 use ListenerLockExpectations;public function __construct(){}protected function allowed(){return['connection'];}
 public function connection($name=null){return$this->expected('connection',func_get_args());}
}
class_alias(ListenerLockDoubles::class,'JMac\Testing\Double');
