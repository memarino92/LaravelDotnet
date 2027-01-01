<?php
namespace LaravelDotnetReference;

// Strict cache/lock boundary adapters for the original JMac uniqueness cases.
class ListenerLockExpectation {
 public ?array $arguments=null;public mixed $result=null;public int $remaining=1;
 public function with(...$arguments){$this->arguments=$arguments;return$this;}
 public function returns($result){$this->result=$result;return$this;}
 public function never(){$this->remaining=0;return$this;}
}
trait ListenerLockExpectations {
 private array $expectations=[];
 public function expects($method){if(!in_array($method,$this->allowed(),true))throw new \RuntimeException('Unsupported listener lock expectation.');return$this->expectations[$method][]=new ListenerLockExpectation;}
 protected function expected($method,$arguments){
  foreach($this->expectations[$method]??[]as$item){if(!$item->remaining)continue;if($item->arguments!==null&&$item->arguments!==$arguments)throw new \RuntimeException('Listener lock argument mismatch: '.$method);$item->remaining--;return$item->result;}
  throw new \RuntimeException('Unexpected listener lock call: '.$method);
 }
 public function verify(){foreach($this->expectations as$list)foreach($list as$item)if($item->remaining)throw new \RuntimeException('Missing listener lock call.');}
}
class ListenerCacheDouble extends \Illuminate\Cache\Repository implements \Illuminate\Contracts\Cache\LockProvider {
 use ListenerLockExpectations;
 public function __construct(){parent::__construct(new \Illuminate\Cache\ArrayStore);}
 protected function allowed(){return['lock','getStore','restoreLock'];}
 public function lock($name,$seconds=0,$owner=null){return$this->expected('lock',func_get_args());}
 public function restoreLock($name,$owner){return$this->expected('restoreLock',func_get_args());}
 public function getStore(){return$this->expected('getStore',func_get_args());}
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
  $double=match($types){[\Illuminate\Contracts\Cache\Repository::class,\Illuminate\Contracts\Cache\LockProvider::class]=>new ListenerCacheDouble,[\Illuminate\Contracts\Cache\Lock::class]=>new ListenerLockDouble,default=>throw new \RuntimeException('Unsupported listener lock double type.')};self::$created[]=$double;return$double;
 }
}
class_alias(ListenerLockDoubles::class,'JMac\Testing\Double');
