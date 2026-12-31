<?php

namespace LaravelDotnetReference;

class DatabaseExpectation
{
    public int $remaining=1;
    public ?array $arguments=null;
    public mixed $result=null;
    public function __construct(public string $name){}
    public function with(...$arguments){$this->arguments=$arguments;return $this;}
    public function returns($result){$this->result=$result;return $this;}
    public function times($count){$this->remaining=$count;return $this;}
    public function never(){$this->remaining=0;return $this;}
}
class RecordingDatabaseVerifier implements \Illuminate\Validation\DatabasePresenceVerifierInterface
{
    public array $expectations=[],$calls=[];
    public ?string $connection=null;
    public function __construct(public int $count=0,public int $multi=0,private bool $strict=false){}
    public function expects($name){$expectation=new DatabaseExpectation($name);$this->expectations[]=$expectation;return $expectation;}
    private function invoke($name,array $arguments,$fallback=null){
        if(!$this->strict)return $fallback;
        foreach($this->expectations as $expected)if($expected->name===$name&&$expected->remaining>0&&($expected->arguments===null||$expected->arguments===$arguments)){$expected->remaining--;return $expected->result;}
        throw new \RuntimeException('Unexpected database verifier call '.$name.' '.json_encode($arguments));
    }
    public function verify(){foreach($this->expectations as $expected)if($expected->remaining!==0)throw new \RuntimeException('Missing database verifier call '.$expected->name);}
    public function setConnection($connection){$this->connection=$connection;$this->invoke('setConnection',[$connection]);}
    public function getCount($collection,$column,$value,$excludeId=null,$idColumn=null,array $extra=[]){
        $result=$this->invoke('getCount',[$collection,$column,$value,$excludeId,$idColumn,$extra],$this->count);
        $this->calls[]=['result'=>$result,'method'=>'getCount','table'=>$collection,'column'=>$column,'value'=>$value,'ignore'=>$excludeId,'idColumn'=>$idColumn,'extra'=>$extra,'connection'=>$this->connection];
        return $result;
    }
    public function getMultiCount($collection,$column,array $values,array $extra=[]){
        $result=$this->invoke('getMultiCount',[$collection,$column,$values,$extra],$this->multi);
        $this->calls[]=['result'=>$result,'method'=>'getMultiCount','table'=>$collection,'column'=>$column,'value'=>array_values($values),'ignore'=>null,'idColumn'=>null,'extra'=>$extra,'connection'=>$this->connection];
        return $result;
    }
}
class Double
{
    public static function for($interface){
        if($interface!==\Illuminate\Validation\DatabasePresenceVerifierInterface::class)throw new \RuntimeException('Unsupported database double');
        return new RecordingDatabaseVerifier(strict:true);
    }
}
