<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queued-listener-callbacks']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class Assertions {
 public static function assertTrue($actual,$message=''){if($actual!==true)throw new \RuntimeException('Original true assertion failed. '.$message);$GLOBALS['assertions'][]=['true',true];}
 public static function assertInstanceOf($class,$actual,$message=''){if(!$actual instanceof $class)throw new \RuntimeException('Original instance assertion failed. '.$message);$GLOBALS['assertions'][]=['instanceOf',true];}
}
class_alias(Assertions::class,'PHPUnit\Framework\Assert');class_alias(Assertions::class,'PHPUnit\Framework\TestCase');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
require $argv[1].'/QueuedEventsTest.php';
$class=\Illuminate\Tests\Events\QueuedEventsTest::class;$selected=['testQueuePropagateDeduplicationIdMethod','testQueuePropagateDeduplicatorMethodOverDeduplicationIdMethod','testQueuePropagateMiddleware'];$cases=[];
foreach($selected as$method){$assertions=[];try{(new $class)->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];}finally{\Illuminate\Container\Container::setInstance(null);}}
$base=json_decode(file_get_contents(__DIR__.'/../tests/LaravelDotnet.Tests/Fixtures/queued-listeners.json'),true,flags:JSON_THROW_ON_ERROR);
$native=array_values(array_filter(get_class_methods($class),fn($method)=>str_starts_with($method,'test')));sort($native);
$covered=array_values(array_filter(array_column($base['cases'],'source'),fn($method)=>in_array($method,$native,true)));$covered=array_merge($covered,$selected);sort($covered);
if($covered!==$native||count($native)!==33||$base['remainingMethods']!==$selected)throw new \RuntimeException('Queued listener fixture coverage no longer partitions the original unit class.');
file_put_contents($argv[2],json_encode(['reference'=>'Original deduplication/middleware methods unchanged with production Dispatcher/QueueFake/SerializableClosure; original assertions and callback invocations execute, no JMac calls in selected methods','sourceSha256'=>hash_file('sha256',$argv[1].'/QueuedEventsTest.php'),'totalUnitMethods'=>count($native),'selectedMethods'=>$selected,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
