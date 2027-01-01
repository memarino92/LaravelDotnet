<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-retry-windows']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
date_default_timezone_set('UTC');
class Assertions {
 protected function setUp():void{}
 protected function tearDown():void{}
 public static function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original same assertion failed.');$GLOBALS['assertions'][]=['same',$actual];}
 public static function assertNull($actual){if($actual!==null)throw new \RuntimeException('Original null assertion failed.');$GLOBALS['assertions'][]=['null',true];}
 public static function assertTrue($actual,$message=''){if($actual!==true)throw new \RuntimeException('Original true assertion failed. '.$message);$GLOBALS['assertions'][]=['true',true];}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');class_alias(Assertions::class,'PHPUnit\Framework\Assert');require $argv[1].'/QueueRetryForAttributeTest.php';
$remaining=['testQueuedMailableUsesTheAttribute','testQueuedNotificationUsesTheAttribute'];$cases=[];$class=\Illuminate\Tests\Queue\QueueRetryForAttributeTest::class;
foreach(get_class_methods($class)as$method){
 if(!str_starts_with($method,'test')||in_array($method,$remaining,true))continue;
 $assertions=[];$test=new$class;(new \ReflectionMethod($test,'setUp'))->invoke($test);
 try{$test->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];}finally{(new \ReflectionMethod($test,'tearDown'))->invoke($test);}
}
file_put_contents($argv[2],json_encode(['reference'=>'Original queue RetryFor job/attribute/listener methods unchanged, production NullQueue deadline calculation, Dispatcher/QueueFake and Carbon clock; mail/notification wrappers remain inventoried','remainingMethods'=>$remaining,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
