<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['row-value-expressions'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);


// DatabaseQueryBuilderTest::testWhereRowValues, testWhereRowValuesArityMismatch, testWhereRowValuesInvalidOperator.
class RowValueUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key,score integer,bonus integer)');$db->statement('insert into users values (1,1,2),(2,2,2),(3,3,1),(4,null,2),(5,4,null)');$cases=[];
foreach(['raw','model'] as $kind)foreach(['=','!=','<','<=','>','>='] as $comparison)foreach([false,true] as $or)foreach(['mixed','expressions','condition'] as $shape)foreach(['bound','expression','null'] as $rhs){
    $query=$kind==='raw'?$db->table('users'):RowValueUser::query();$query->where('id',$or?'=':'>', $or?1:0);
    $columns=match($shape){'mixed'=>['score',$db->raw('coalesce(bonus, 0)')],'expressions'=>[$db->raw('coalesce(score, 0)'),$db->raw('coalesce(bonus, 0)')],'condition'=>[$db->raw('score is not null'),'bonus']};
    $values=match($rhs){'bound'=>[2,2],'expression'=>[2,$db->raw('1 + 1')],'null'=>[null,2]};
    $method=$or?'orWhereRowValues':'whereRowValues';$query->$method($columns,$comparison,$values);
    $cases[]=['kind'=>$kind,'comparison'=>$comparison,'or'=>$or,'shape'=>$shape,'rhs'=>$rhs,'sql'=>$query->toRawSql(),'bindings'=>$query->getBindings(),'ids'=>$query->orderBy('id')->pluck('id')->all()];
}
$errors=[];
foreach(['arity','operator'] as $type){$query=$db->table('users')->where('id',1);try{$query->whereRowValues(['score','bonus'],$type==='operator'?'< (1, 2) or 1=1 or (1, 2) <':'<',$type==='arity'?[1]:[1,2]);throw new RuntimeException('Expected validation failure.');}catch(InvalidArgumentException $error){$errors[]=['type'=>$type,'sql'=>$query->toRawSql(),'message'=>$error->getMessage()];}}
file_put_contents($argv[2],json_encode(['cases'=>$cases,'errors'=>$errors],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
