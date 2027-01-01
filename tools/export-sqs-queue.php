<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['sqs-queue']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
require $argv[1].'/Dispatchable.php';require $argv[1].'/Queueable.php';
require $argv[1].'/helpers.php';require $argv[1].'/InteractsWithUniqueJobs.php';require $argv[1].'/PendingDispatch.php';require $argv[1].'/PendingChain.php';
foreach(['FakeSqsJob','FakeSqsJobWithDeduplication','FakeSqsJobWithDelayAttribute','FakeSqsJobWithMessageGroup']as$file)require $argv[1].'/'.$file.'.php';
require __DIR__.'/sqs-boundary-doubles.php';
class Assertions {
 public ?\Throwable $expectedException=null;
 public function assertSame($expected,$actual,$message=''){if($expected!==$actual)throw new \RuntimeException('Original same assertion failed. '.$message);$GLOBALS['assertions'][]=['same',$actual];}
 public function assertEquals($expected,$actual,$message=''){if($expected!=$actual)throw new \RuntimeException('Original equals assertion failed. '.$message);$GLOBALS['assertions'][]=['equals',$actual];}
 public function assertInstanceOf($class,$actual,$message=''){if(!$actual instanceof $class)throw new \RuntimeException('Original instance assertion failed. '.$message);$GLOBALS['assertions'][]=['instanceOf',class_basename($actual)];}
 public function assertNull($actual,$message=''){if($actual!==null)throw new \RuntimeException('Original null assertion failed. '.$message);$GLOBALS['assertions'][]=['null',null];}
 public function assertTrue($actual,$message=''){if($actual!==true)throw new \RuntimeException('Original true assertion failed. '.$message);$GLOBALS['assertions'][]=['true',true];}
 public function assertNotFalse($actual,$message=''){if($actual===false)throw new \RuntimeException('Original not-false assertion failed. '.$message);$GLOBALS['assertions'][]=['notFalse',$actual];}
 public function assertNotEmpty($actual,$message=''){if(empty($actual))throw new \RuntimeException('Original nonempty assertion failed. '.$message);$GLOBALS['assertions'][]=['notEmpty',true];}
 public function assertNotNull($actual,$message=''){if($actual===null)throw new \RuntimeException('Original nonnull assertion failed. '.$message);$GLOBALS['assertions'][]=['notNull',true];}
 public function assertFalse($actual,$message=''){if($actual!==false)throw new \RuntimeException('Original false assertion failed. '.$message);$GLOBALS['assertions'][]=['false',false];}
 public function assertArrayNotHasKey($key,$array,$message=''){if(array_key_exists($key,$array))throw new \RuntimeException('Original missing-key assertion failed. '.$message);$GLOBALS['assertions'][]=['arrayNotHasKey',$key];}
 public function assertCount($expected,$actual,$message=''){if(count($actual)!==$expected)throw new \RuntimeException('Original count assertion failed. '.$message);$GLOBALS['assertions'][]=['count',count($actual)];}
 public function assertIsArray($actual,$message=''){if(!is_array($actual))throw new \RuntimeException('Original array assertion failed. '.$message);$GLOBALS['assertions'][]=['isArray',true];}
 public function assertEqualsCanonicalizing($expected,$actual,$message=''){sort($expected);sort($actual);if($expected!=$actual)throw new \RuntimeException('Original canonical assertion failed. '.$message);$GLOBALS['assertions'][]=['canonical',$actual];}
 public function assertStringStartsWith($prefix,$actual,$message=''){if(!str_starts_with($actual,$prefix))throw new \RuntimeException('Original prefix assertion failed. '.$message);$GLOBALS['assertions'][]=['startsWith',$prefix];}
 public function fail($message=''){throw new \RuntimeException('Original failure assertion: '.$message);}
 public function expectExceptionObject($error){$this->expectedException=$error;}
 public function status(){return new class {public function isSuccess(){return true;}};}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');eval('namespace JMac\Testing\Integrations\PHPUnit;trait VerifiesDoubles {}');require $argv[1].'/QueueSqsQueueTest.php';
$class=\Illuminate\Tests\Queue\QueueSqsQueueTest::class;
$selected=array_values(array_filter(get_class_methods($class),fn($method)=>str_starts_with($method,'test')));
$cases=[];foreach($selected as$method){$assertions=[];SqsDoubles::$created=[];$test=new$class;(new \ReflectionMethod($class,'setUp'))->invoke($test);try{
 $caught=null;try{$test->$method();}catch(\Throwable $error){$caught=$error;}
 if($test->expectedException){$expected=$test->expectedException;if(!$caught||get_class($caught)!==get_class($expected)||$caught->getMessage()!==$expected->getMessage())throw new \RuntimeException('Original expected exception assertion failed.',previous:$caught);$assertions[]=['exception',class_basename($caught),$caught->getMessage()];}elseif($caught)throw$caught;
 SqsDoubles::verifyAll();(new \ReflectionMethod($class,'assertEverySqsCommandWasSent'))->invoke($test);$cases[]=['source'=>$method,'assertions'=>$assertions];
 }finally{(new \ReflectionMethod($class,'resetTestState'))->invoke($test);\Illuminate\Container\Container::setInstance(null);}}
$all=array_values(array_filter(get_class_methods($class),fn($method)=>str_starts_with($method,'test')));$remaining=array_values(array_diff($all,$selected));
if(count(array_unique($selected))!==count($selected)||array_diff($selected,$all))throw new \RuntimeException('SQS method selection is duplicated or absent from the pinned original class.');
function normalizeSqsObservation($value){if(is_array($value))return array_map(__NAMESPACE__.'\\normalizeSqsObservation',$value);if(is_string($value)&&str_starts_with($value,'dedupe-{"'))return'dedupe-<original-payload>';return$value;}
file_put_contents($argv[2],json_encode(['reference'=>'All original QueueSqsQueueTest methods unchanged; production SqsQueue/SqsJob and AWS SDK MockHandler verify exact commands/parameters and exhaust expectations without network requests; configured container/cache/transaction boundaries validate arguments and exact call counts; original assertions execute before recording and original-payload dedupe normalization','selectedMethods'=>$selected,'remainingMethods'=>$remaining,'cases'=>normalizeSqsObservation($cases)],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
