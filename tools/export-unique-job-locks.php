<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['unique-job-locks']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class Job {use \Illuminate\Bus\Queueable; public function __construct(public int $uniqueFor){} public string $uniqueId='shared';}
$cases=[];
foreach([0,1,5]as$duration){
 \Carbon\Carbon::setTestNow('2026-01-01 00:00:00 UTC');
 $store=new \Illuminate\Cache\ArrayStore;$locks=new \Illuminate\Bus\UniqueLock(new \Illuminate\Cache\Repository($store));
 $first=new Job($duration);$second=new Job($duration);$results=[];
 $results[]=$locks->acquire($first);$results[]=$first->uniqueLockOwner!=='';
 $results[]=$locks->acquire($second);$results[]=empty($second->uniqueLockOwner);
 \Carbon\Carbon::setTestNow(\Carbon\Carbon::now()->addSeconds($duration?:1000));
 $results[]=$locks->acquire($second);
 $locks->release($first);$third=new Job($duration);$results[]=$locks->acquire($third);
 $locks->release($second);$results[]=$locks->acquire(new Job($duration));
 $cases[]=['duration'=>$duration,'results'=>$results];
}
\Carbon\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['reference'=>'Native UniqueLock with ArrayStore and controlled Carbon clock','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
