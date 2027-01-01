<?php
namespace LaravelDotnetReference;

// Narrow adapters for the original JMac Stringable-ID read-boundary case.
class IdExpectation {
 public ?array $arguments=null;public mixed $result=null;public int $calls=0;
 public function with(...$arguments){$this->arguments=$arguments;return$this;}
 public function returns($result){$this->result=$result;return$this;}
}
trait IdExpectations {
 private array $expectations=[];
 public function allows($method){if(!in_array($method,$this->allowedMethods(),true)||isset($this->expectations[$method]))throw new \RuntimeException('Unsupported ID double expectation.');return$this->expectations[$method]=new IdExpectation;}
 protected function expected($method,array $arguments){$expectation=$this->expectations[$method]??throw new \RuntimeException('Unexpected ID double call.');if(++$expectation->calls!==1||($expectation->arguments!==null&&$expectation->arguments!==$arguments))throw new \RuntimeException('ID double arguments/call count failed.');return$expectation->result;}
 public function verify(){foreach($this->expectations as$expectation)if($expectation->calls!==1)throw new \RuntimeException('Missing ID double call.');}
}
class IdBuilder extends \Illuminate\Database\Query\Builder {
 use IdExpectations;
 public function __construct(){}
 protected function allowedMethods(){return['when','orderBy','pluck'];}
 public function when($value=null,?callable $callback=null,?callable $default=null){$result=$this->expected('when',func_get_args());$actual=parent::when($value,$callback,$default);if($result!==$actual)throw new \RuntimeException('Production conditional result differs.');return$actual;}
 public function orderBy($column,$direction='asc'){$result=$this->expected('orderBy',func_get_args());$actual=parent::orderBy($column,$direction);if($result!==$actual)throw new \RuntimeException('Production ordering result differs.');return$actual;}
 public function pluck($column,$key=null){return$this->expected('pluck',func_get_args());}
}
class IdConnection extends \Illuminate\Database\Connection {
 use IdExpectations;
 public function __construct(){parent::__construct(fn()=>throw new \RuntimeException('Unexpected PDO access.'));}
 protected function allowedMethods(){return['table'];}
 public function table($table,$as=null){return$this->expected('table',func_get_args());}
}
class IdResolver extends \Illuminate\Database\ConnectionResolver {
 use IdExpectations;
 protected function allowedMethods(){return['connection'];}
 public function connection($name=null){$result=$this->expected('connection',func_get_args());$this->addConnection($name,$result);return parent::connection($name);}
}
class IdDoubles {
 public static array $created=[];
 public static function for($class){$double=match($class){\Illuminate\Database\Query\Builder::class=>new IdBuilder,\Illuminate\Database\ConnectionInterface::class=>new IdConnection,\Illuminate\Database\ConnectionResolverInterface::class=>new IdResolver,default=>throw new \RuntimeException('Unsupported ID double type.')};self::$created[]=$double;return$double;}
}
class_alias(IdDoubles::class,'JMac\Testing\Double');
