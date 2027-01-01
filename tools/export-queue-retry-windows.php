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
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original same assertion failed.');$GLOBALS['assertions'][]=['same',$actual];}
 public function assertNull($actual){if($actual!==null)throw new \RuntimeException('Original null assertion failed.');$GLOBALS['assertions'][]=['null',true];}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');require $argv[1].'/QueueRetryForAttributeTest.php';
$remaining=['testQueuedMailableUsesTheAttribute','testQueuedNotificationUsesTheAttribute','testQueuedListenerUsesTheAttribute'];$cases=[];$class=\Illuminate\Tests\Queue\QueueRetryForAttributeTest::class;
foreach(get_class_methods($class)as$method){
 if(!str_starts_with($method,'test')||in_array($method,$remaining,true))continue;
 $assertions=[];$test=new$class;(new \ReflectionMethod($test,'setUp'))->invoke($test);
 try{$test->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];}finally{(new \ReflectionMethod($test,'tearDown'))->invoke($test);}
}
file_put_contents($argv[2],json_encode(['reference'=>'Original queue RetryFor job/attribute methods unchanged, production NullQueue deadline calculation and Carbon clock; mail/notification/listener wrappers remain inventoried','remainingMethods'=>$remaining,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
