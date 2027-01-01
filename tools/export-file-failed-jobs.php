<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['file-failed-jobs']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
function normalize($value){if(is_object($value))$value=(array)$value;if(!is_array($value))return$value;$result=[];foreach($value as$key=>$item)$result[$key]=$key==='exception'?'<exception>':normalize($item);return$result;}
class Assertions {
 public function assertEquals($expected,$actual){if($expected!=$actual)throw new \RuntimeException('Original equality assertion failed.');$GLOBALS['assertions'][]=['equals',normalize($actual)];}
 public function assertNull($actual){if($actual!==null)throw new \RuntimeException('Original null assertion failed.');$GLOBALS['assertions'][]=['null',true];}
 public function assertEmpty($actual){if(!empty($actual))throw new \RuntimeException('Original empty assertion failed.');$GLOBALS['assertions'][]=['empty',true];}
 public function assertCount($expected,$actual){if(count($actual)!==$expected)throw new \RuntimeException('Original count assertion failed.');$GLOBALS['assertions'][]=['count',count($actual)];}
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original same assertion failed.');$GLOBALS['assertions'][]=['same',$actual];}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');require $argv[1].'/FileFailedJobProviderTest.php';
$class=\Illuminate\Tests\Queue\FileFailedJobProviderTest::class;$cases=[];
foreach(get_class_methods($class)as$method){
 if(!str_starts_with($method,'test'))continue;
 \Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');$counter=0;
 \Illuminate\Support\Str::createUuidsUsing(function()use(&$counter){return \Ramsey\Uuid\Uuid::fromString('00000000-0000-4000-8000-'.str_pad((string)++$counter,12,'0',STR_PAD_LEFT));});
 $assertions=[];$test=new$class;(new \ReflectionMethod($class,'setUp'))->invoke($test);
 try{$test->$method();$cases[]=['source'=>$method,'assertions'=>$assertions];}finally{$path=(new \ReflectionProperty($class,'path'))->getValue($test);if(file_exists($path))unlink($path);\Illuminate\Support\Str::createUuidsNormally();}
}
class FailingFileWriter extends \Illuminate\Queue\Failed\FileFailedJobProvider {protected function write(array $jobs){throw new \RuntimeException('write failure');}}
// Additional production observations cover policy boundaries absent from the original class.
$edges=[];$path=tempnam(sys_get_temp_dir(),'laravel-file-failures-');
try{
 foreach([0,1,2,-1,-2]as$limit){
  file_put_contents($path,'[]');$provider=new \Illuminate\Queue\Failed\FileFailedJobProvider($path);
  foreach([1,2,3,4]as$id)$provider->log('db','q',json_encode(['uuid'=>$id]),new \Exception('failure'));
  $limited=new \Illuminate\Queue\Failed\FileFailedJobProvider($path,$limit);$returned=$limited->log('db','q','{"uuid":5}',new \Exception('failure'));
  $edges[]=['kind'=>'retention','limit'=>$limit,'returned'=>$returned,'ids'=>$limited->ids()];
 }
 file_put_contents($path,'[]');$provider=new \Illuminate\Queue\Failed\FileFailedJobProvider($path);$provider->log('db','0','{"uuid":1}',new \Exception('failure'));$provider->log('db','','{"uuid":"1"}',new \Exception('failure'));
 $edges[]=['kind'=>'strict-ids-filters','integer'=>$provider->find(1)->id,'string'=>$provider->find('1')->id,'countZero'=>$provider->count(queue:'0'),'countEmpty'=>$provider->count(queue:''),'idsZero'=>$provider->ids('0'),'idsEmpty'=>$provider->ids('')];
 file_put_contents($path,'[]');$provider->log('db','01','{"uuid":1}',new \Exception('failure'));$provider->log('db','1','{"uuid":2}',new \Exception('failure'));$provider->log('db','2','{"uuid":3}',new \Exception('failure'));$matched=$provider->ids('1');$strictCount=$provider->count(queue:'1');$provider->flush(queue:'1');$edges[]=['kind'=>'numeric-queue-ids','matched'=>$matched,'strictCount'=>$strictCount,'remaining'=>$provider->ids()];
 file_put_contents($path,'[]');$provider->log('db','q','{"uuid":"now"}',new \Exception('failure'));$provider->prune(\Illuminate\Support\Carbon::now());$edges[]=['kind'=>'inclusive-prune','count'=>$provider->count()];
 $provider->log('db','q','{"uuid":"now"}',new \Exception('failure'));\Illuminate\Support\Carbon::setTestNow('2026-01-02 00:00:00 UTC');$provider->log('db','q','{"uuid":"future"}',new \Exception('failure'));\Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00 UTC');$provider->flush();$edges[]=['kind'=>'flush-future','ids'=>$provider->ids()];
 file_put_contents($path,'[]');$nested='leaf';for($i=0;$i<100;$i++)$nested=['nested'=>$nested];$payload=json_encode(['uuid'=>'deep','data'=>$nested]);$provider->log('db','q',$payload,new \Exception('failure'));$edges[]=['kind'=>'deep-payload','count'=>$provider->count(),'payload'=>$provider->all()[0]->payload];
 foreach(['','  ','{bad','null','{}','123','"text"',"\xEF\xBB\xBF[]"]as$content){file_put_contents($path,$content);$edges[]=['kind'=>'invalid-document','content'=>base64_encode($content),'count'=>$provider->count()];}
 $store=new \Illuminate\Cache\ArrayStore;$cache=new \Illuminate\Cache\Repository($store);$resolutions=0;$failing=new FailingFileWriter($path,100,function()use(&$resolutions,$cache){$resolutions++;return$cache;});$failing->all();$failing->count();$failing->ids();$failing->find('missing');$before=$resolutions;
 try{$failing->flush();throw new \LogicException('Expected write failure.');}catch(\RuntimeException $error){if($error->getMessage()!=='write failure')throw$error;}
 $probe=$store->lock('laravel-failed-jobs',5);$available=$probe->get();$probe->release();$edges[]=['kind'=>'lock-on-failure','before'=>$before,'after'=>$resolutions,'available'=>$available];
}finally{unlink($path);\Illuminate\Support\Carbon::setTestNow();}
file_put_contents($argv[2],json_encode(['reference'=>'All original FileFailedJobProviderTest methods on real files; deterministic UUID/time factories; exception text normalized after original equality assertions','remainingMethods'=>[],'cases'=>$cases,'edges'=>$edges],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
