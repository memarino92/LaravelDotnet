<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queue-pause-resume']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class Assertions {
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original same assertion failed.');$GLOBALS['assertions'][]=['same',$actual];}
 public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Original true assertion failed.');$GLOBALS['assertions'][]=['true',true];}
 public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Original false assertion failed.');$GLOBALS['assertions'][]=['false',false];}
 public function assertNull($actual){if($actual!==null)throw new \RuntimeException('Original null assertion failed.');$GLOBALS['assertions'][]=['null',true];}
 public function assertInstanceOf($expected,$actual){if(!$actual instanceof $expected)throw new \RuntimeException('Original instance assertion failed.');$GLOBALS['assertions'][]=['instance',class_basename($actual)];}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');require $argv[1].'/QueuePauseResumeTest.php';
class NativePauseTest extends \Illuminate\Tests\Queue\QueuePauseResumeTest {
 protected function createManager($cache){
  $factory=new class($cache) implements \Illuminate\Contracts\Cache\Factory {public function __construct(private $cache){}public function store($name=null){return$this->cache;}};
  return new \Illuminate\Queue\QueueManager(['config'=>['queue.default'=>'redis','queue.connections.redis'=>['driver'=>'redis'],'queue.connections.database'=>['driver'=>'database']],'cache'=>$factory,'events'=>new \Illuminate\Events\Dispatcher]);
 }
}
$cases=[];
foreach(get_class_methods(NativePauseTest::class)as$method){
 if(!str_starts_with($method,'test'))continue;\Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');$assertions=[];$test=new NativePauseTest;
 (new \ReflectionMethod($test,'setUp'))->invoke($test);$test->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];
}
\Illuminate\Support\Carbon::setTestNow();
class NativeParser {use \Illuminate\Queue\Console\Concerns\ParsesQueue;private array $laravel=['config'=>['queue.default'=>'redis']];public function parse($value){return$this->parseQueue($value);}}
$parser=new NativeParser;$parsing=[];foreach(['0','redis:0',':emails',':','redis:',' emails ']as$argument)$parsing[]=['argument'=>$argument,'result'=>$parser->parse($argument)];
file_put_contents($argv[2],json_encode(['reference'=>'All original pause/resume methods; native cache-factory test-double boundary replaced by a real single-repository Factory implementation','remainingMethods'=>[],'cases'=>$cases,'parsing'=>$parsing],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
