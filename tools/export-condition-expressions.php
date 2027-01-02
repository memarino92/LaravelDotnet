<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['condition-expressions'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original condition-expression tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned condition-expression runtime changed: '.$path);
// DatabaseQueryBuilderTest::testWhereExpression and testHavingExpression.
class FixtureCondition implements Illuminate\Contracts\Database\Query\ConditionExpression {public function __construct(private readonly string $sql){}public function getValue(Illuminate\Database\Grammar $grammar){return $this->sql;}}
class ConditionSale extends Illuminate\Database\Eloquent\Model {protected $table='sales';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table sales (id integer primary key, department text, price integer, note text)');$db->statement("insert into sales values (1,'A',10,'@p0'),(2,'A',20,'other'),(3,'B',30,'@p0'),(4,'C',null,'other')");
$conditions=['where'=>['1 = 1','1 = 0','1','price >= 20','price is null','(price >= 20 or price is null)',"note = '@p0'"],'having'=>['1 = 1','1 = 0','1','total >= 2','peak is null','(total >= 2 or peak is null)',"max(note) = '@p0'"]];
$cases=[];
foreach(['raw','model'] as $kind)foreach($conditions as $stage=>$expressions)foreach($expressions as $sql)foreach([false,true] as $or)foreach([0,2] as $minimum){
    $query=$kind==='raw'?$db->table('sales'):ConditionSale::query();
    if($stage==='where')$query->select('id','department','price','note')->where('id',$or?'=':'>',$minimum);
    else $query->select('department')->selectRaw('count(*) as total')->selectRaw('max(price) as peak')->groupBy('department')->having('total',$or?'=':'>',$minimum);
    $method=$stage==='where'?($or?'orWhere':'where'):($or?'orHaving':'having');$query->$method(new FixtureCondition($sql));
    $cases[]=['kind'=>$kind,'stage'=>$stage,'expression'=>$sql,'or'=>$or,'minimum'=>$minimum,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'items'=>$query->orderBy($stage==='where'?'id':'department')->get()->map(static fn($item)=>$item instanceof Illuminate\Database\Eloquent\Model?$item->getAttributes():(array)$item)->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
