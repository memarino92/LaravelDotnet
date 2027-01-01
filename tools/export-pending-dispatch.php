<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['pending-dispatch']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
require $argv[1].'/Dispatchable.php';require $argv[1].'/InteractsWithUniqueJobs.php';require $argv[1].'/Queueable.php';require $argv[1].'/PendingDispatch.php';
class Assertions {
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original assertSame failed.');$GLOBALS['assertions'][]=['same',is_object($actual)?['type'=>get_class($actual)]:$actual];}
 public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Original assertTrue failed.');$GLOBALS['assertions'][]=['true',$actual];}
 public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Original assertFalse failed.');$GLOBALS['assertions'][]=['false',$actual];}
 public function assertNull($actual){if($actual!==null)throw new \RuntimeException('Original assertNull failed.');$GLOBALS['assertions'][]=['null',$actual];}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');require $argv[1].'/BusPendingDispatchTest.php';
$class=\Illuminate\Tests\Bus\BusPendingDispatchTest::class;$setup=new \ReflectionMethod($class,'setUp');$cases=[];
foreach(get_class_methods($class)as$method){if(!str_starts_with($method,'test'))continue;$assertions=[];$test=new$class;$setup->invoke($test);$test->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];}
file_put_contents($argv[2],json_encode(['reference'=>'Original BusPendingDispatchTest configuration methods; native destructor disabled by original test subclass','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
