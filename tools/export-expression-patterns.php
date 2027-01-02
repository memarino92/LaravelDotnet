<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['expression-patterns'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);


// DatabaseQueryBuilderTest::testWhereLikeClauseSqlite, expanded with expression columns.
class PatternUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key,name text)');$db->table('users')->insert([['id'=>1,'name'=>'Alpha'],['id'=>2,'name'=>'alpha'],['id'=>3,'name'=>'beta'],['id'=>4,'name'=>'Hell* world?end'],['id'=>5,'name'=>null],['id'=>6,'name'=>"caf\u{00e9}"],['id'=>7,'name'=>'[a]'],['id'=>8,'name'=>'?star*']]);$cases=[];
foreach(['raw','model'] as $kind)foreach([false,true] as $not)foreach([false,true] as $or)foreach([false,true] as $sensitive)foreach(['lower(name)',"coalesce(name, '')",'name is not null'] as $column)foreach(['%a%','A%','Hell* _orld?%','%_','[%]','','?%',"%\u{00e9}%"] as $pattern){
    $query=$kind==='raw'?$db->table('users'):PatternUser::query();$query->where('id',$or?'=':'>', $or?1:0);
    $method=($or?'orWhere':'where').($not?'NotLike':'Like');$query->$method($db->raw($column),$pattern,$sensitive);
    $cases[]=['kind'=>$kind,'not'=>$not,'or'=>$or,'sensitive'=>$sensitive,'column'=>$column,'pattern'=>$pattern,'sql'=>$query->toRawSql(),'bindings'=>$query->getBindings(),'ids'=>$query->orderBy('id')->pluck('id')->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
