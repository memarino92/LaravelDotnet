<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['model-predicates'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original predicate tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned predicate runtime changed: '.$path);
// DatabaseQueryBuilderTest: testBasicWheres/WhereNot/WhereColumn, testWhereBetweens/BetweenColumns,
// testWhereAll/Any/None, testWhereLikeClauseSqlite, testBasicWhereNulls/NotNulls, testWhereRowValues.
class PredicateUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key, age integer, name text, email text, min_age integer, max_age integer, deleted_at text)');
$db->statement("insert into users values (1,20,'one',null,18,30,null),(2,26,'Two','two@test',30,40,null),(3,30,'three','three@test',25,35,null),(4,40,'Other',null,0,50,'2020-01-01')");
$cases=[];
foreach(['basic','not','null','notnull','multi-null','like','notlike','column','column-set','between','notbetween','between-columns','notbetween-columns','row','raw','dictionary','values','nested','all','any','none','callback-all','callback-any','callback-none'] as $operation)foreach([false,true] as $or)foreach([0,1,3] as $minimum){
    $query=PredicateUser::query()->where('id','>',$minimum);$prefix=$or?'orWhere':'where';
    $callbacks=[static fn($q)=>$q->where('age','>=',26),static fn($q)=>$q->where('name','like','%o%')];
    switch($operation){
        case 'basic':$query->$prefix('age','>=',26);break;
        case 'not':$m=$prefix.'Not';$query->$m('age','>=',26);break;
        case 'null':case 'notnull':case 'multi-null':$m=$prefix.($operation==='notnull'?'NotNull':'Null');$query->$m($operation==='multi-null'?['email','deleted_at']:'email');break;
        case 'like':case 'notlike':$m=$prefix.($operation==='like'?'Like':'NotLike');$query->$m('name','%o%');break;
        case 'column':case 'column-set':$m=$prefix.'Column';if($operation==='column')$query->$m('age','>','min_age');else $query->$m([['age','>','min_age'],['age','<=','max_age']]);break;
        case 'between':case 'notbetween':$m=$prefix.($operation==='between'?'Between':'NotBetween');$query->$m('age',[20,30]);break;
        case 'between-columns':case 'notbetween-columns':$m=$prefix.($operation==='between-columns'?'BetweenColumns':'NotBetweenColumns');$query->$m('age',['min_age','max_age']);break;
        case 'row':$m=$prefix.'RowValues';$query->$m(['id','age'],'>',[1,25]);break;
        case 'raw':$m=$prefix.'Raw';$query->$m('age >= ? and name != ?',[26,'Other']);break;
        case 'dictionary':$query->$prefix(['age'=>26,'name'=>'Two']);break;
        case 'values':$query->$prefix([['age','>=',26],['name','!=','Other']]);break;
        case 'nested':$query->$prefix(static fn($q)=>$q->where('age','>=',26)->orWhere('name','one'));break;
        default:$family=ucfirst(str_replace('callback-','',$operation));$m=$prefix.$family;if(str_starts_with($operation,'callback-'))$query->$m($callbacks);else $query->$m(['name','email'],'like','%o%');break;
    }
    $cases[]=['operation'=>$operation,'or'=>$or,'minimum'=>$minimum,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'ids'=>$query->orderBy('id')->pluck('id')->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
