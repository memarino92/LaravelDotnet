<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['relative-date-predicates'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original relative-date tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned relative-date runtime changed: '.$path);
// testWherePast/UsesArray, testWhereFuture, NowOrPast/Future and the Today-relative cases.
class FixtureTemporalRecord extends Illuminate\Database\Eloquent\Model {protected $table='periods';public $timestamps=false;}
date_default_timezone_set('UTC');$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table periods (id integer primary key, a text, b text)');
$rows=[['2000-01-01 23:59:59','2000-01-02 00:00:00'],['2000-01-02 12:34:56','2000-01-02 12:34:57'],['2000-01-02 00:00:00','2000-01-03 00:00:00'],['2000-01-03 00:00:00','2000-01-01 00:00:00'],[null,'2000-01-02 18:00:00'],['2000-01-02 12:34:56.000000',null]];
foreach($rows as $index=>[$a,$b])$db->table('periods')->insert(['id'=>$index+1,'a'=>$a,'b'=>$b]);$db->enableQueryLog();$cases=[];
$rules=json_decode(file_get_contents(__DIR__.'/relative-date-predicates.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($rules as $rule)foreach([false,true] as $or)foreach(['raw','model'] as $kind)foreach(['a',['a','b'],[]] as $columns)foreach([false,true] as $baseline)foreach(['2000-01-02T00:00:00.000000Z','2000-01-02T12:34:56.123456Z'] as $now){
    Illuminate\Support\Carbon::setTestNow($now);$method=($or?'OrWhere':'Where').$rule['name'];$query=$kind==='raw'?$db->table('periods'):FixtureTemporalRecord::query();if($baseline)$query->where('id',0);
    $db->flushQueryLog();$same=$query->$method($columns)===$query;$base=$kind==='model'?$query->getQuery():$query;$bindings=$db->prepareBindings($base->getBindings());$before=count($db->getQueryLog());$ids=$query->orderBy('id')->get()->pluck('id')->all();
    $cases[]=['method'=>$method,'kind'=>$kind,'columns'=>$columns,'baseline'=>$baseline,'now'=>$now,'expected'=>['same'=>$same,'bindings'=>$bindings,'before'=>$before,'ids'=>$ids,'queries'=>count($db->getQueryLog())]];
}
Illuminate\Support\Carbon::setTestNow();file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
