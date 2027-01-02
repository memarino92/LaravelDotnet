<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['calendar-predicates'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original calendar tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned calendar runtime changed: '.$path);
// DatabaseQueryBuilderTest::testWhereDateSqlite/WhereTimeSqlite/WhereTimeOperatorOptionalSqlite,
// testWhereDaySqlite/WhereMonthSqlite/WhereYearSqlite; expanded across value types and Eloquent.
class CalendarEvent extends Illuminate\Database\Eloquent\Model {protected $table='events';public $timestamps=false;}
date_default_timezone_set('UTC');$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table events (id integer primary key, created_at text)');$db->statement("insert into events values (1,'2015-12-21 22:00:00'),(2,'2014-05-01 09:30:00'),(3,null),(4,'2016-01-02 00:00:00')");
$cases=[];
foreach(['raw','model'] as $kind)foreach(['Date','Time','Day','Month','Year'] as $family)foreach([false,true] as $or)foreach(['=','>=','<=','shorthand'] as $comparison)foreach(['scalar','datetime','offset','only','expression'] as $valueKind){
    $query=$kind==='raw'?$db->table('events'):CalendarEvent::query();$query->where('id','>',$or?2:0);$method=($or?'orWhere':'where').$family;
    $scalar=match($family){'Date'=>'2015-12-21','Time'=>'22:00:00','Day'=>21,'Month'=>12,'Year'=>2015};
    $expression=is_string($scalar)?"'".$scalar."'":(string)$scalar;
    $value=match($valueKind){'datetime','only'=>new DateTimeImmutable('2015-12-21 22:00:00'),'offset'=>new DateTimeImmutable('2015-12-21 22:00:00+05:30'),'expression'=>$db->raw($expression),default=>$scalar};
    if($comparison==='shorthand')$query->$method('created_at',$value);else $query->$method('created_at',$comparison,$value);
    $cases[]=['kind'=>$kind,'family'=>$family,'or'=>$or,'comparison'=>$comparison,'valueKind'=>$valueKind,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'ids'=>$query->orderBy('id')->pluck('id')->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
