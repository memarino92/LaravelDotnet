<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['scalar-subqueries'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original scalar subquery tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned scalar subquery runtime changed: '.$path);
// Integration QueryBuilderTest::testWhereValueSubQuery, testWhereValueSubQueryBuilder and testSelect.
class ScalarPost extends Illuminate\Database\Eloquent\Model {protected $table='posts';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table posts (id integer primary key, title text)');$db->table('posts')->insert([['id'=>1,'title'=>'Foo Post'],['id'=>2,'title'=>'Bar Post']]);
$cases=[];
foreach(['raw','model'] as $kind)foreach(['callback','builder','expression','right','both','right-callback'] as $shape)foreach(['=','!=','<','>='] as $operator)foreach(['Sub query value','Does not match'] as $value)foreach([false,true] as $or){
    $query=$kind==='raw'?$db->table('posts'):ScalarPost::query();$method=$or?'orWhere':'where';$query->where('id',$or?-1:1);
    $source=$db->query()->selectRaw('?', ['Sub query value']);
    if($shape==='callback')$query->$method(static fn($q)=>$q->selectRaw('?', ['Sub query value']),$operator,$value);
    elseif($shape==='builder')$query->$method($source,$operator,$value);
    elseif($shape==='expression')$query->$method(new Illuminate\Database\Query\Expression("'Sub query value'"),$operator,$value);
    elseif($shape==='right')$query->$method(new Illuminate\Database\Query\Expression("'".$value."'"),$operator,$source);
    elseif($shape==='both')$query->$method($source,$operator,$db->query()->selectRaw('?',[$value]));
    else $query->$method('title',$operator,static fn($q)=>$q->selectRaw('?',[$value]));
    $cases[]=['kind'=>$kind,'shape'=>$shape,'operator'=>$operator,'value'=>$value,'or'=>$or,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'ids'=>$query->orderBy('id')->pluck('id')->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
