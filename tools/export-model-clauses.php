<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['model-clauses'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original clause tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned clause runtime changed: '.$path);
// DatabaseQueryBuilderTest::testGroupBys/testOrderBys/testReorder/testHavings/testNestedHavings/testRawHavings.
class ClauseSale extends Illuminate\Database\Eloquent\Model {protected $table='sales';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table sales (id integer primary key, department text, price integer)');$db->statement("insert into sales values (1,'Books',10),(2,'Books',20),(3,'Games',30),(4,'Games',40),(5,'Music',null)");
$cases=[];
foreach(['value','or','raw','or-raw','nested','or-nested','null','notnull','or-null','or-notnull','between','notbetween','or-between','or-notbetween'] as $having)foreach(['group','group-raw'] as $group)foreach(['desc','raw','reorder'] as $order)foreach([1,2] as $minimum){
    $query=ClauseSale::query()->select('department')->selectRaw('count(*) as total')->selectRaw('max(price) as peak')->where('id','>',0);
    if($group==='group')$query->groupBy('department');else $query->groupByRaw('department || ?', ['']);
    switch($having){
        case 'value':$query->having('total','>=',$minimum);break;
        case 'or':$query->having('total','>',5)->orHaving('total','>=',$minimum);break;
        case 'raw':$query->havingRaw('total >= ?',[$minimum]);break;
        case 'or-raw':$query->havingRaw('total > ?', [5])->orHavingRaw('total >= ?',[$minimum]);break;
        case 'nested':$query->having(static fn($q)=>$q->having('total','>=',$minimum)->orHaving('peak','>',35));break;
        case 'or-nested':$query->having('total','>',5)->orHaving(static fn($q)=>$q->having('total','>=',$minimum)->having('peak','>',15));break;
        case 'null':$query->havingNull('peak');break;
        case 'notnull':$query->havingNotNull('peak');break;
        case 'or-null':$query->having('total','>',5)->orHavingNull('peak');break;
        case 'or-notnull':$query->having('total','>',5)->orHavingNotNull('peak');break;
        case 'between':$query->havingBetween('total',[$minimum,2]);break;
        case 'notbetween':$query->havingNotBetween('total',[$minimum,2]);break;
        case 'or-between':$query->having('total','>',5)->orHavingBetween('total',[$minimum,2]);break;
        default:$query->having('total','>',5)->orHavingNotBetween('total',[$minimum,2]);break;
    }
    if($order==='desc')$query->orderByDesc('department');elseif($order==='raw')$query->orderByRaw('department || ? desc',['']);else $query->orderByRaw('department || ? desc',['discard'])->reorder('department');
    $cases[]=['having'=>$having,'group'=>$group,'order'=>$order,'minimum'=>$minimum,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'items'=>$query->get()->map(static fn($item)=>$item->getAttributes())->all(),'count'=>$query->toBase()->getCountForPagination()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
