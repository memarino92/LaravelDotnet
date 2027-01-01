<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['failed-job-providers']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
function normalize($value){if(is_string($value)&&str_starts_with($value,'Exception:'))return'<exception>';return$value;}
class Assertions {
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original assertSame failed.');$GLOBALS['assertions'][]=['same',normalize($actual)];}
 public function assertEmpty($actual){if(!empty($actual))throw new \RuntimeException('Original assertEmpty failed.');$GLOBALS['assertions'][]=['empty',true];}
 public function assertCount($expected,$actual){if(count($actual)!==$expected)throw new \RuntimeException('Original assertCount failed.');$GLOBALS['assertions'][]=['count',count($actual)];}
 public function assertNull($actual){if($actual!==null)throw new \RuntimeException('Original assertNull failed.');$GLOBALS['assertions'][]=['null',true];}
 public function assertNotNull($actual){if($actual===null)throw new \RuntimeException('Original assertNotNull failed.');$GLOBALS['assertions'][]=['notNull',true];}
 public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Original assertTrue failed.');$GLOBALS['assertions'][]=['true',true];}
 public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Original assertFalse failed.');$GLOBALS['assertions'][]=['false',false];}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');
require __DIR__.'/failed-job-id-doubles.php';require $argv[1].'/DatabaseFailedJobProviderTest.php';require $argv[1].'/DatabaseUuidFailedJobProviderTest.php';$cases=[];$remaining=[];
foreach(['numeric'=>\Illuminate\Tests\Queue\DatabaseFailedJobProviderTest::class,'uuid'=>\Illuminate\Tests\Queue\DatabaseUuidFailedJobProviderTest::class]as$kind=>$class)foreach(get_class_methods($class)as$method){
 if(!str_starts_with($method,'test'))continue;IdDoubles::$created=[];
 \Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');$assertions=[];$test=new$class;if(method_exists($class,'setUp'))(new \ReflectionMethod($class,'setUp'))->invoke($test);$test->$method();foreach(IdDoubles::$created as$double)$double->verify();$cases[]=['kind'=>$kind,'source'=>$method,'assertions'=>$assertions];
}
\Illuminate\Support\Carbon::setTestNow();file_put_contents($argv[2],json_encode(['reference'=>'All original failed-job provider tests; real SQLite except the Stringable-ID case with verified read/resolver expectations and production conditional/ordering logic; exception strings normalized after exact assertions','remainingMethods'=>$remaining,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
