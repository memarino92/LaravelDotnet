<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['null-queue']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class UncapturableCommand {
 public function __serialize(){throw new \RuntimeException('A null queue serialized a command.');}
 public function __clone(){throw new \RuntimeException('A null queue cloned a command.');}
 public function handle(){throw new \RuntimeException('A null queue executed a command.');}
}
$hooks=0;\Illuminate\Queue\Queue::createPayloadUsing(function()use(&$hooks){$hooks++;throw new \RuntimeException('A null queue created a payload.');});
try {
 $queue=(new \Illuminate\Queue\Connectors\NullConnector)->connect([]);$queue->setConnectionName('disabled');$command=new UncapturableCommand;
 $observed=['connection'=>$queue->getConnectionName(),'push'=>$queue->push($command,'data','q'),'later'=>$queue->later(new \stdClass,$command,'data','q'),'pushOn'=>$queue->pushOn('q',$command),'laterOn'=>$queue->laterOn('q',new \stdClass,$command),'raw'=>$queue->pushRaw('{invalid','q',['x'=>new \stdClass]),'bulk'=>$queue->bulk([$command,$command],'data','q'),'pop'=>$queue->pop('q')];
 foreach(['size','pendingSize','delayedSize','reservedSize','totalSize','totalPendingSize','totalDelayedSize','totalReservedSize','creationTimeOfOldestPendingJob']as$method)$observed[$method]=$queue->$method();
 foreach(['pendingJobs','delayedJobs','reservedJobs','allPendingJobs','allDelayedJobs','allReservedJobs']as$method)$observed[$method]=$queue->$method()->all();
 $observed['payloadHooks']=$hooks;
}finally{\Illuminate\Queue\Queue::createPayloadUsing(null);}
file_put_contents($argv[2],json_encode(['reference'=>'Production native NullConnector/NullQueue observations, not original unit-test methods; forbidden capture/clone/execute and payload hooks remain untouched','observed'=>$observed],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
