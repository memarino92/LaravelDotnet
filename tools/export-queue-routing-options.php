<?php
namespace LaravelDotnetReference;
$uriIdentifierReplay=true;
require __DIR__.'/export-uri-query-interactions.php';
foreach ($manifest['fixtures']['queue-routing-options']['installedFiles'] as $file=>$hash)
    if (hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash) throw new \RuntimeException('Installed queue routing source differs from pin: '.$file);
require $argv[1].'/Dispatchable.php';require $argv[1].'/Queueable.php';
function routeValue($value) {
    if ($value instanceof \UnitEnum || $value instanceof \Illuminate\Support\Stringable) return native($value);
    if (is_array($value)) { $entries=[];foreach ($value as $key=>$item) $entries[]=['key'=>(string)$key,'value'=>routeValue($item)];return ['type'=>'array','entries'=>$entries]; }
    if (is_object($value)) return ['type'=>'queue-object','class'=>get_class($value),'queue'=>routeValue($value->queue??null),'connection'=>routeValue($value->connection??null)];
    return native($value);
}
class ObservedQueueRoutes extends \Illuminate\Queue\QueueRoutes {
    private int $depth=0;
    public function __construct() { $GLOBALS['events'][]=['op'=>'new-routes','id'=>spl_object_id($this)]; }
    private function record($method,$arguments,$invoke) {
        $record=$this->depth++===0;
        try { $result=$invoke(); }
        finally { $this->depth--; }
        if ($record) {
            $ordered=[];$reflection=new \ReflectionMethod(\Illuminate\Queue\QueueRoutes::class,$method);
            foreach ($reflection->getParameters() as $index=>$parameter) $ordered[]=array_key_exists($index,$arguments)?$arguments[$index]:(array_key_exists($parameter->getName(),$arguments)?$arguments[$parameter->getName()]:$parameter->getDefaultValue());
            $GLOBALS['events'][]=['op'=>'call','id'=>spl_object_id($this),'method'=>$method,'arguments'=>array_map(routeValue(...),$ordered),'result'=>routeValue($result)];
        }
        return $result;
    }
    public function set(...$arguments) { return $this->record('set',$arguments,fn()=>parent::set(...$arguments)); }
    public function all(...$arguments) { return $this->record('all',$arguments,fn()=>parent::all(...$arguments)); }
    public function getQueue(...$arguments) { return $this->record('getQueue',$arguments,fn()=>parent::getQueue(...$arguments)); }
    public function getConnection(...$arguments) { return $this->record('getConnection',$arguments,fn()=>parent::getConnection(...$arguments)); }
    public function getRoute(...$arguments) { return $this->record('getRoute',$arguments,fn()=>parent::getRoute(...$arguments)); }
    public function forward(...$arguments) { return $this->record('forward',$arguments,fn()=>parent::forward(...$arguments)); }
    public function forwardedQueue(...$arguments) { return $this->record('forwardedQueue',$arguments,fn()=>parent::forwardedQueue(...$arguments)); }
}
class ObservedQueueAttribute extends \Illuminate\Queue\Attributes\Queue {
    public function __construct($value) { try { parent::__construct($value);$GLOBALS['events'][]=['op'=>'queue-attribute','value'=>routeValue($value),'result'=>$this->queue]; } catch (\Throwable $error) { $GLOBALS['events'][]=['op'=>'queue-attribute','value'=>routeValue($value),'error'=>get_class($error)];throw $error; } }
}
class ObservedConnectionAttribute extends \Illuminate\Queue\Attributes\Connection {
    public function __construct($value) { try { parent::__construct($value);$GLOBALS['events'][]=['op'=>'connection-attribute','value'=>routeValue($value),'result'=>$this->connection]; } catch (\Throwable $error) { $GLOBALS['events'][]=['op'=>'connection-attribute','value'=>routeValue($value),'error'=>get_class($error)];throw $error; } }
}
$source=str_replace('use Illuminate\Queue\QueueRoutes;','use LaravelDotnetReference\ObservedQueueRoutes as QueueRoutes;',file_get_contents($argv[1].'/QueueRoutesTest.php'));
file_put_contents($argv[1].'/ReplayQueueRoutesTest.php',$source);require $argv[1].'/ReplayQueueRoutesTest.php';
$source=str_replace(['use Illuminate\Queue\Attributes\Queue;','use Illuminate\Queue\Attributes\Connection;'],['use LaravelDotnetReference\ObservedQueueAttribute as Queue;','use LaravelDotnetReference\ObservedConnectionAttribute as Connection;'],file_get_contents($argv[1].'/QueueAttributesTest.php'));
file_put_contents($argv[1].'/ReplayQueueAttributesTest.php',$source);require $argv[1].'/ReplayQueueAttributesTest.php';
$methods=[];$cases=[];
foreach ([\Illuminate\Tests\Queue\QueueRoutesTest::class,\Illuminate\Tests\Queue\QueueAttributesTest::class] as $class)
foreach (get_class_methods($class) as $method) if (str_starts_with($method,'test')) {
    $events=[];(new $class)->$method();$methods[]=$class.'::'.$method;$cases[]=['source'=>$class.'::'.$method,'events'=>$events];
}
enum NumericQueue: int { case Zero=0;case One=1; }
foreach (['',null,false,true,0,1,-1,1.5,1e20,1e-7,1.2345678901234567,-0.0,'0','redis',NumericQueue::Zero,NumericQueue::One,[],new \stdClass,\Illuminate\Support\Str::of('stringable')] as $value)
foreach ([ObservedQueueAttribute::class,ObservedConnectionAttribute::class] as $type) {
    $events=[];try { new $type($value); } catch (\Throwable) {}$cases[]=['source'=>'queue-option-values','events'=>$events];
}
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR|JSON_PRESERVE_ZERO_FRACTION)."\n");
