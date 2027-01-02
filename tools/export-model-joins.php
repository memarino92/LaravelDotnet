<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['model-joins'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original join tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned join runtime changed: '.$path);
// DatabaseQueryBuilderTest::testBasicJoins/testCrossJoins/testJoinSub/testLeftJoinSub/testRightJoinSub/testCrossJoinSubs.
class JoinUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
class JoinOrder extends Illuminate\Database\Eloquent\Model {protected $table='orders';public $timestamps=false;}
class ActiveJoinOrder extends JoinOrder {protected static function booted(): void {static::addGlobalScope('active',static fn($q)=>$q->where('active',1));}}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key, name text)');$db->statement('create table orders (id integer primary key, user_id integer, total integer, active integer)');
$db->statement("insert into users values (1,'Alice'),(2,'Bob'),(3,'Carol');");$db->statement('insert into orders values (1,1,10,1),(2,1,30,0),(3,2,50,1),(4,99,70,1)');
$cases=[];
foreach(['inner','left','right','cross','inner-on','left-on','right-on','cross-on','join-where','left-where','right-where','inner-sub','left-sub','right-sub','cross-sub'] as $shape)foreach(['builder','model','scoped'] as $sourceKind)foreach([0,20,50] as $minimum){
    $sub=str_ends_with($shape,'-sub');if(!$sub&&$sourceKind!=='builder')continue;
    $query=JoinUser::query()->select('users.id as user_id','users.name','orders.id as order_id','orders.total')->whereRaw('? >= ?',[$minimum,0]);
    $configure=static fn($join)=>$join->on('users.id','=','orders.user_id')->where('orders.active',1);
    if($sub){
        $source=match($sourceKind){'model'=>JoinOrder::query(),'scoped'=>ActiveJoinOrder::query(),default=>$db->table('orders')};$source->where('total','>=',$minimum);
        $method=match($shape){'inner-sub'=>'joinSub','left-sub'=>'leftJoinSub','right-sub'=>'rightJoinSub',default=>'crossJoinSub'};
        if($shape==='cross-sub')$query->$method($source,'orders');elseif($minimum===0)$query->$method($source,'orders',$configure);elseif($minimum===20)$query->$method($source,'orders','users.id','orders.user_id');else $query->$method($source,'orders','users.id','=','orders.user_id');
    }elseif(str_ends_with($shape,'-where')){
        $method=match($shape){'join-where'=>'joinWhere','left-where'=>'leftJoinWhere',default=>'rightJoinWhere'};$query->$method('orders','orders.active','=',$minimum===0?1:0);
    }else{
        $method=match(explode('-',$shape)[0]){'inner'=>'join','left'=>'leftJoin','right'=>'rightJoin',default=>'crossJoin'};
        if(str_ends_with($shape,'-on'))$query->$method('orders',$configure);elseif($shape==='cross')$query->crossJoin('orders');elseif($minimum===20)$query->$method('orders','users.id','orders.user_id');else $query->$method('orders','users.id','=','orders.user_id');
    }
    $query->orderBy('users.id')->orderBy('orders.id');
    $cases[]=['shape'=>$shape,'sourceKind'=>$sourceKind,'minimum'=>$minimum,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'items'=>$query->get()->map(static fn($item)=>$item->getAttributes())->all(),'count'=>$query->count()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
