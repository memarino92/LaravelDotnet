<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['negated-expressions'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);


// DatabaseQueryBuilderTest::testBasicWhereNot, testBasicOrWhereNot, testWhereNot and testWhereExpression.
class NegatedUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
class NegatedCondition implements Illuminate\Contracts\Database\Query\ConditionExpression {public function getValue(Illuminate\Database\Grammar $grammar){return 'score is not null';}}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key,score integer)');$db->statement('insert into users values (1,1),(2,2),(3,3),(4,null),(5,4)');$cases=[];
foreach(['raw','model'] as $kind)foreach([false,true] as $or)foreach(['expression','condition','subquery','callback','model-source'] as $shape)foreach(['=','!=','>'] as $comparison)foreach(['bound','expression','null'] as $rhs){
    if($comparison==='>'&&$rhs==='null')continue;
    $query=$kind==='raw'?$db->table('users'):NegatedUser::query();$query->where('id',$or?'=':'>', $or?1:0);
    $configure=fn($q)=>$q->from('users as lookup')->select('lookup.score')->whereColumn('lookup.id','users.id')->where('lookup.id','>',0);
    $source=$db->query();$configure($source);$model=NegatedUser::query();$configure($model);
    $column=match($shape){'expression'=>$db->raw('coalesce(score, 0)'),'condition'=>new NegatedCondition(),'subquery'=>$source,'callback'=>$configure,'model-source'=>$model};
    $value=match($rhs){'bound'=>2,'expression'=>$db->raw('2'),'null'=>null};
    $method=$or?'orWhereNot':'whereNot';$query->$method($column,$comparison,$value);
    $cases[]=['kind'=>$kind,'or'=>$or,'shape'=>$shape,'comparison'=>$comparison,'rhs'=>$rhs,'sql'=>$query->toRawSql(),'ids'=>$query->orderBy('id')->pluck('id')->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
