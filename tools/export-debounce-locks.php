<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['debounce-locks']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class Job {public function __construct(public int $debounceFor){} public string $debounceId='shared';}
$cases=[];
foreach([0,1,5,40]as$delay)foreach([null,0,10]as$wait){
 \Carbon\Carbon::setTestNow('2026-01-01 00:00:00 UTC');
 $locks=new \Illuminate\Bus\DebounceLock(new \Illuminate\Cache\Repository(new \Illuminate\Cache\ArrayStore));$job=new Job($delay);$results=[];
 $first=$locks->acquire($job,null,$wait);$results[]=$first['maxWaitExceeded'];$results[]=strlen($first['owner']);
 \Carbon\Carbon::setTestNow(\Carbon\Carbon::now()->addSeconds(10));
 $second=$locks->acquire($job,null,$wait);$results[]=$second['maxWaitExceeded'];$results[]=$first['owner']!==$second['owner'];
 $locks->release($job,$first['owner']);$results[]=$locks->getCurrentOwner($job)===$second['owner'];
 $results[]=$locks->acquire($job,null,$wait)['maxWaitExceeded'];
 \Carbon\Carbon::setTestNow(\Carbon\Carbon::now()->addSeconds(max($delay*10,300)));$results[]=$locks->getCurrentOwner($job)===null;
 $cases[]=['delay'=>$delay,'wait'=>$wait,'results'=>$results];
}
\Carbon\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['reference'=>'Native DebounceLock with ArrayStore and controlled Carbon clock; owner values normalized to length and identity relationships','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
