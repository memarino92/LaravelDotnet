<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach ($manifest['fixtures']['queueable-options']['installedFiles'] as $file=>$hash)
    if (hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash) throw new \RuntimeException('Queueable source differs from pin: '.$file);
class Assertions { public function assertSame($expected,$actual) { if($expected!==$actual) throw new \RuntimeException('Original queueable assertion failed.'); } }
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');
function option($value) {
    if ($value instanceof \UnitEnum) return ['type'=>'enum','class'=>(new \ReflectionClass($value))->getShortName(),'name'=>$value->name];
    if ($value instanceof \Closure) return ['type'=>'callback'];
    if ($value instanceof \DateTimeInterface) return ['type'=>'date','value'=>$value->format('Y-m-d\TH:i:s.uP')];
    if ($value instanceof \DateInterval) return ['type'=>'interval','seconds'=>$value->s];
    if (is_array($value)) return array_map(option(...),array_values($value));
    if ($value instanceof \stdClass) return ['type'=>'object','name'=>$value->name??null];
    return $value;
}
function snapshot($job) {
    return ['connection'=>$job->connection,'queue'=>$job->queue,'chainConnection'=>$job->chainConnection,'chainQueue'=>$job->chainQueue,'group'=>$job->messageGroup,'delay'=>option($job->delay),'afterCommit'=>$job->afterCommit,'middleware'=>option($job->middleware),'deduplicator'=>$job->deduplicator===null?null:($job->deduplicator)('job'),'debounceOwner'=>$job->debounceOwner,'uniqueLockOwner'=>$job->uniqueLockOwner];
}
function observe($job,$method,$arguments,$invoke) {
    $result=$invoke();$GLOBALS['events'][]=['method'=>$method,'arguments'=>array_map(option(...),$arguments),'state'=>snapshot($job),'self'=>$result===$job];return $result;
}
$methods=['onConnection','onQueue','allOnConnection','allOnQueue','onGroup','withDeduplicator','delay','withoutDelay','afterCommit','beforeCommit','through'];
$declaration='namespace LaravelDotnetReference; trait ObservedQueueable { use \\Illuminate\\Bus\\Queueable {';
foreach($methods as $method) $declaration.=$method.' as private native'.ucfirst($method).';';$declaration.='}';
foreach($methods as $method) $declaration.='public function '.$method.'(...$arguments) { return observe($this,"'.$method.'",$arguments,fn()=> $this->native'.ucfirst($method).'(...$arguments)); }';
$declaration.='}';eval($declaration);
class Command { use ObservedQueueable; }
$source=str_replace('use Illuminate\Bus\Queueable;','use LaravelDotnetReference\ObservedQueueable as Queueable;',file_get_contents($argv[1].'/QueueableTest.php'));
file_put_contents($argv[1].'/ReplayQueueableTest.php',$source);require $argv[1].'/ReplayQueueableTest.php';
$originalMethods=[];$cases=[];
foreach(['testOnConnection'=>'connectionDataProvider','testAllOnConnection'=>'connectionDataProvider','testOnQueue'=>'queuesDataProvider','testAllOnQueue'=>'queuesDataProvider'] as $method=>$provider) {
    $originalMethods[]=$method;
    foreach(\Illuminate\Tests\Bus\QueueableTest::$provider() as $name=>$arguments) { $events=[];(new \Illuminate\Tests\Bus\QueueableTest)->$method(...$arguments);$cases[]=['source'=>$method.':'.$name,'events'=>$events]; }
}
enum GroupName:string {case Reports='reports';} enum GroupCase {case High;}
foreach(['reports',GroupName::Reports,GroupCase::High,null] as $group) { $events=[];(new Command)->onGroup($group);$cases[]=['source'=>'group-values','events'=>$events]; }
foreach([null,0,30,[5,10],new \DateTimeImmutable('2026-01-01T00:00:00+00:00'),new \DateInterval('PT10S')] as $delay) { $events=[];(new Command)->delay($delay)->withoutDelay()->afterCommit()->beforeCommit();$cases[]=['source'=>'delay-values','events'=>$events]; }
foreach([null,'middleware',[],['one','two'],(object)['name'=>'middleware'],[(object)['name'=>'one'],(object)['name'=>'two']]] as $middleware) { $events=[];(new Command)->through(['old'])->through($middleware);$cases[]=['source'=>'middleware-values','events'=>$events]; }
$events=[];(new Command)->withDeduplicator(fn($job)=>'dedupe:'.$job)->withDeduplicator(null);$cases[]=['source'=>'deduplicator-values','events'=>$events];
$events=[];(new Command)->allOnConnection('redis')->onConnection('sqs')->allOnQueue('all')->onQueue('single')->allOnConnection(null)->allOnQueue(null);$cases[]=['source'=>'independent-chain-options','events'=>$events];
file_put_contents($argv[2],json_encode(['originalMethods'=>$originalMethods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
