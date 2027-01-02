<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['mixed-column-predicates'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);


// DatabaseQueryBuilderTest::testWhereAll, testWhereAny, testWhereNone and Or variants.
class MixedColumnCondition implements Illuminate\Contracts\Database\Query\ConditionExpression {public function getValue(Illuminate\Database\Grammar $grammar){return 'score is not null';}}
class MixedColumnUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key,score integer,bonus integer)');$db->statement('insert into users values (1,1,2),(2,2,2),(3,3,1),(4,null,2),(5,4,null)');$cases=[];
foreach(['raw','model'] as $kind)foreach(['all','any','none'] as $mode)foreach([false,true] as $or)foreach(['expressions','mixed','callback','condition','empty'] as $shape)foreach([null,1,2,3] as $value){
    $query=$kind==='raw'?$db->table('users'):MixedColumnUser::query();$query->where('id',$or?'=':'>', $or?1:0);
    $columns=match($shape){
        'expressions'=>[$db->raw('coalesce(score, 0)'),$db->raw('coalesce(bonus, 0)')],
        'mixed'=>['score',$db->raw('coalesce(bonus, 0)')],
        'callback'=>[$db->raw('coalesce(score, 0)'),fn($q)=>$q->selectRaw('coalesce(bonus, 0)')],
        'condition'=>['score',new MixedColumnCondition()],
        'empty'=>[]
    };
    $method=($or?'orWhere':'where').ucfirst($mode);$query->$method($columns,'=',$value);
    $cases[]=['kind'=>$kind,'mode'=>$mode,'or'=>$or,'shape'=>$shape,'value'=>$value,'sql'=>$query->toRawSql(),'ids'=>$query->orderBy('id')->pluck('id')->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
