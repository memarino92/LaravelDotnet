<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['expression-ranges'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original range tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned range runtime changed: '.$path);
// DatabaseQueryBuilderTest::testWhereBetweenColumns/OrWhereBetweenColumns/OrWhereNotBetweenColumns,
// testWhereValueBetween/OrWhereValueBetween/WhereValueNotBetween/OrWhereValueNotBetween.
class FixtureRange extends Illuminate\Database\Eloquent\Model {protected $table='ranges';public $timestamps=false;}
class ScopedFixtureRange extends FixtureRange {protected static function booted(): void {static::addGlobalScope('selected',static fn($q)=>$q->where('id',2));}}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table ranges (id integer primary key, score integer, min_value integer, max_value integer, start_at text, end_at text)');
$db->statement("insert into ranges values (1,3,1,5,'2020-01-01 00:00:00','2020-01-02 00:00:00'),(2,7,5,10,'2020-01-02 00:00:00','2020-01-03 00:00:00'),(3,8,null,10,null,'2020-01-02 00:00:00'),(4,6,10,5,'2020-01-03 00:00:00','2020-01-01 00:00:00')");
$cases=[];
foreach(['raw','model'] as $kind)foreach(['column','value'] as $family)foreach($family==='column'?['column','expression','builder','callback','model']:['number','null','expression','date','date-expression'] as $input)foreach(['columns','expressions','mixed-lower','mixed-upper','constants','dates'] as $bounds)foreach([false,true] as $or)foreach([false,true] as $not){
    $query=$kind==='raw'?$db->table('ranges'):FixtureRange::query();$query->where('id',$or?'=':'>',$or?2:0);
    $lower=match($bounds){'expressions','mixed-lower'=>$db->raw('min_value + 1'),'constants'=>$db->raw('1'),'dates'=>'start_at',default=>'min_value'};
    $upper=match($bounds){'expressions','mixed-upper'=>$db->raw('max_value + 1'),'constants'=>$db->raw('2'),'dates'=>'end_at',default=>'max_value'};
    if($family==='column'){
        $operand=match($input){'expression'=>$db->raw('score + 1'),'builder'=>$db->table('ranges')->select('score')->where('id',2)->orderByDesc('id')->limit(1),'callback'=>static fn($q)=>$q->selectRaw('?', [7]),'model'=>ScopedFixtureRange::query()->select('score')->where('score','>',0),default=>'score'};
        $method=($or?'orWhere':'where').($not?'NotBetweenColumns':'BetweenColumns');
    }else{
        $operand=match($input){'number'=>7,'null'=>null,'expression'=>$db->raw('score'),'date'=>'2020-01-01 19:30:00',default=>$db->raw("'2020-01-01 19:30:00'")};
        $method=($or?'orWhere':'where').($not?'ValueNotBetween':'ValueBetween');
    }
    $query->$method($operand,[$lower,$upper]);
    $cases[]=['kind'=>$kind,'family'=>$family,'input'=>$input,'bounds'=>$bounds,'or'=>$or,'not'=>$not,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'ids'=>$query->orderBy('id')->pluck('id')->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
