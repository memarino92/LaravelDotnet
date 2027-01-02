<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['expression-contracts'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original SQL expression tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned SQL expression runtime changed: '.$path);
// DateBasedWheresExpressionIsNotBound, RawWhereIns, RawExpressionsInSelect,
// InsertGetIdMethodRemovesExpressions, MultipleInsertsWithExpressionValues and WithAggregateAlias.
class CustomSqlValue implements Illuminate\Contracts\Database\Query\Expression {public function __construct(private readonly string $sql){}public function getValue(Illuminate\Database\Grammar $grammar){return $this->sql;}}
class CustomSqlCondition extends CustomSqlValue implements Illuminate\Contracts\Database\Query\ConditionExpression {}
class ExpressionItem extends Illuminate\Database\Eloquent\Model {protected $table='items';public $timestamps=false;}
class ExpressionParent extends Illuminate\Database\Eloquent\Model {protected $table='parents';public $timestamps=false;public function items(){return $this->hasMany(ExpressionItem::class,'parent_id');}}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table items (id integer primary key, created_at text, name text, options text, parent_id integer, score integer)');$db->statement('create table parents (id integer primary key, name text)');$db->statement("insert into parents values (1,'A'),(2,'B')");
$seed=[['created_at'=>'2020-01-01 12:00:00','id'=>1,'name'=>'one','options'=>'{"list":[1,2]}','parent_id'=>1,'score'=>1],['created_at'=>'2020-01-02 13:00:00','id'=>2,'name'=>'two','options'=>'{"list":[3]}','parent_id'=>1,'score'=>3],['created_at'=>null,'id'=>3,'name'=>null,'options'=>null,'parent_id'=>2,'score'=>null]];
$db->enableQueryLog();$cases=[];
$operations=['where-value','where-left','where-left-short','or-where-left','or-where-left-short','in','range','date','time','day','month','year','json-contains','json-length','projection','order','order-desc','insert','batch','insert-ignore','insert-id','upsert','update','aggregate-sum','aggregate-avg','aggregate-min','aggregate-max'];
foreach(['raw','model'] as $kind)foreach(['builtin','custom','condition'] as $expressionKind)foreach($operations as $operation){
    if(str_starts_with($operation,'aggregate-')&&$kind==='raw')continue;
    $db->table('items')->delete();$db->table('items')->insert($seed);$make=static fn($sql)=>match($expressionKind){'builtin'=>$db->raw($sql),'condition'=>new CustomSqlCondition($sql),default=>new CustomSqlValue($sql)};
    $write=in_array($operation,['insert','batch','insert-ignore','insert-id','upsert','update'],true);$result=null;
    if(str_starts_with($operation,'aggregate-')){
        $function=substr($operation,10);$query=ExpressionParent::query()->withAggregate('items',$make('score + 1'),$function)->orderBy('id');$db->flushQueryLog();$items=$query->get()->map(static fn($item)=>$item->getAttributes())->all();$log=$db->getQueryLog()[0];
    }elseif($write){
        $query=$kind==='raw'?$db->table('items'):ExpressionItem::query();
        $row=static fn($id,$score)=>['created_at'=>$make("'2020-01-03 14:00:00'"),'id'=>$make((string)$id),'name'=>$make("lower('HELLO')"),'options'=>'{"list":[]}','parent_id'=>2,'score'=>$make($score)];
        $db->flushQueryLog();
        match($operation){'insert'=>$query->insert($row(4,'2 + 2')),'batch'=>$query->insert([$row(4,'2 + 2'),$row(5,'3 + 3')]),'insert-ignore'=>$query->insertOrIgnore($row(1,'9')),'insert-id'=>$result=$query->insertGetId($row(4,'2 + 2')),'upsert'=>$query->upsert([$row(1,'9')],['id'],['score']),default=>$query->where('id',1)->update(['score'=>$make('score + 5')])};
        $log=$db->getQueryLog()[0];$items=$db->table('items')->orderBy('id')->get()->map(static fn($item)=>(array)$item)->all();
    }else{
        $query=$kind==='raw'?$db->table('items'):ExpressionItem::query();$query->where('id',str_starts_with($operation,'or-')?'=':'>',str_starts_with($operation,'or-')?1:0);
        switch($operation){
            case 'where-value':$query->where('score',$make('3'));break;
            case 'where-left':$query->where($make('score + 1'),'>',3);break;
            case 'where-left-short':$query->where($make('score + 1'),2);break;
            case 'or-where-left':$query->orWhere($make('score + 1'),'>',3);break;
            case 'or-where-left-short':$query->orWhere($make('score + 1'),2);break;
            case 'in':$query->whereIn('score',[$make('1'),$make('3')]);break;
            case 'range':$query->whereBetweenColumns($make('score'),[$make('1'),$make('3')]);break;
            case 'date':$query->whereDate('created_at',$make("'2020-01-01'"));break;
            case 'time':$query->whereTime('created_at',$make("'12:00:00'"));break;
            case 'day':$query->whereDay('created_at',$make("'01'"));break;
            case 'month':$query->whereMonth('created_at',$make("'01'"));break;
            case 'year':$query->whereYear('created_at',$make('2020'));break;
            case 'json-contains':$query->whereJsonContains('options->list',$make('1'));break;
            case 'json-length':$query->whereJsonLength('options->list',$make('2'));break;
            case 'projection':$query->select('id')->selectExpression($make('score + 1'),'computed');break;
            case 'order':$query->orderBy($make('score + 1'),'desc');break;
            default:$query->orderByDesc($make('score + 1'));break;
        }
        $query->orderBy('id');$db->flushQueryLog();$items=$query->get()->map(static fn($item)=>$item instanceof Illuminate\Database\Eloquent\Model?$item->getAttributes():(array)$item)->all();$log=$db->getQueryLog()[0];
    }
    $cases[]=['kind'=>$kind,'expressionKind'=>$expressionKind,'operation'=>$operation,'sql'=>$log['query'],'bindings'=>$db->prepareBindings($log['bindings']),'items'=>$items,'result'=>$result];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
