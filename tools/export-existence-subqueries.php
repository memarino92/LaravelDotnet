<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['existence-subqueries'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original existence tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned existence runtime changed: '.$path);
// DatabaseQueryBuilderTest::testWhereExists, expanded with bindings, scoped models and composed sources.
class ExistenceUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
class ExistenceOrder extends Illuminate\Database\Eloquent\Model {protected $table='orders';public $timestamps=false;}
class ActiveExistenceOrder extends ExistenceOrder {protected static function booted(): void {static::addGlobalScope('active',static fn($q)=>$q->where('active',1));}}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key)');$db->statement('create table orders (id integer primary key, user_id integer, active integer)');
$db->table('users')->insert([['id'=>1],['id'=>2],['id'=>3],['id'=>4]]);$db->table('orders')->insert([['id'=>1,'user_id'=>1,'active'=>1],['id'=>2,'user_id'=>1,'active'=>0],['id'=>3,'user_id'=>2,'active'=>0],['id'=>4,'user_id'=>3,'active'=>1]]);
$cases=[];
foreach(['raw','model'] as $kind)foreach(['builder','callback','model','scoped'] as $sourceKind)foreach(['correlated','empty','union','nested'] as $shape)foreach(['whereExists','whereNotExists','orWhereExists','orWhereNotExists'] as $method)foreach([0,1,3] as $minimum){
    $query=$kind==='raw'?$db->table('users'):ExistenceUser::query();$query->where('users.id','>',str_starts_with($method,'or')?3:$minimum);
    $configure=static function($source) use($shape,$minimum,$db){
        if($shape==='nested')$source->fromSub($db->table('orders')->where('id','>',$minimum),'orders');else $source->from('orders');
        $source->whereColumn('orders.user_id','users.id')->where('orders.id','>',$minimum);
        if($shape==='empty')$source->where('orders.id',-1);
        elseif($shape==='union')$source->unionAll($db->table('orders')->where('id',2)->whereColumn('orders.user_id','users.id'));
    };
    if($sourceKind==='callback')$source=$configure;else{$source=match($sourceKind){'scoped'=>ActiveExistenceOrder::query(),'model'=>ExistenceOrder::query(),default=>$db->query()};$configure($source);}
    $query->$method($source);
    $cases[]=['kind'=>$kind,'sourceKind'=>$sourceKind,'shape'=>$shape,'method'=>$method,'minimum'=>$minimum,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'ids'=>$query->orderBy('users.id')->pluck('users.id')->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
