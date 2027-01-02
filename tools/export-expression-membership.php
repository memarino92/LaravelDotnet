<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['expression-membership'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);


// DatabaseQueryBuilderTest::testBasicWhereIns, testRawWhereIns, testEmptyWhereIns,
// testEmptyWhereNotIns, testWhereIntegerInRaw and testSubSelectWhereIns.
class MembershipUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key,score integer)');$db->statement('insert into users values (1,1),(2,2),(3,3),(4,null),(5,4)');$cases=[];
foreach(['raw','model'] as $kind)foreach([false,true] as $not)foreach([false,true] as $or)foreach(['coalesce(score, 0)','score is not null'] as $column)foreach(['list','expressions','empty','null','integer','integer-empty','subquery','callback','model-source'] as $shape){
    $query=$kind==='raw'?$db->table('users'):MembershipUser::query();$query->where('id',$or?'=':'>', $or?1:0);
    $method=($or?'orWhere':'where').(str_starts_with($shape,'integer')?'Integer':'').($not?'NotIn':'In').(str_starts_with($shape,'integer')?'Raw':'');
    $source=$db->table('users')->select('score')->where('id','<=',3);
    $values=match($shape){'list'=>[1,3],'expressions'=>[1,$db->raw('1 + 2')],'empty','integer-empty'=>[],'null'=>[null,2],'integer'=>['1','3'],'subquery'=>$source,'callback'=>fn($q)=>$q->from('users')->select('score')->where('id','<=',3),'model-source'=>MembershipUser::query()->select('score')->where('id','<=',3)};
    $query->$method($db->raw($column),$values);
    $cases[]=['kind'=>$kind,'not'=>$not,'or'=>$or,'column'=>$column,'shape'=>$shape,'sql'=>$query->toRawSql(),'ids'=>$query->orderBy('id')->pluck('id')->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
