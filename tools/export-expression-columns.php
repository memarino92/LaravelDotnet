<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['expression-columns'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original expression-column tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned expression-column runtime changed: '.$path);
// BasicWhereColumn, WhereBetweens, BasicWhereNullExpressionsMysql, GroupBys,
// Havings/HavingExpression/HavingNull/HavingBetween, expanded with SQLite expression operands.
class ColumnValue implements Illuminate\Contracts\Database\Query\Expression {public function __construct(private readonly string $sql){}public function getValue(Illuminate\Database\Grammar $grammar){return $this->sql;}}
class ColumnCondition extends ColumnValue implements Illuminate\Contracts\Database\Query\ConditionExpression {}
class ExpressionMeasure extends Illuminate\Database\Eloquent\Model {protected $table='measures';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table measures (id integer primary key, category text, score integer, baseline integer, optional integer)');$db->statement("insert into measures values (1,'A',1,1,null),(2,'A',3,2,5),(3,'B',null,0,null),(4,'C',5,7,null),(5,'C',null,null,null)");
$cases=[];
foreach(['raw','model'] as $kind)foreach(['builtin','custom','condition'] as $expressionKind)foreach(['where-column','where-column-short','where-between','where-null','where-null-list','having','having-short','having-null','having-between','group'] as $operation)foreach([false,true] as $or)foreach([false,true] as $not){
    $query=$kind==='raw'?$db->table('measures'):ExpressionMeasure::query();$make=static fn($sql)=>match($expressionKind){'builtin'=>$db->raw($sql),'condition'=>new ColumnCondition($sql),default=>new ColumnValue($sql)};
    $where=str_starts_with($operation,'where-');
    if($where){
        $query->where('id',$or?'=':'>',$or?2:0);$prefix=$or?'orWhere':'where';
        if($operation==='where-column'){$method=$prefix.'Column';$query->$method($make('score + 1'),$not?'!=':'>','baseline');}
        elseif($operation==='where-column-short'){$method=$prefix.'Column';$query->$method('score',$make('baseline'));}
        elseif($operation==='where-between'){$method=$prefix.($not?'NotBetween':'Between');$query->$method($make('score + 1'),[1,5]);}
        else {$method=$prefix.($not?'NotNull':'Null');$query->$method($operation==='where-null'?$make('nullif(score, 3)'):[$make('nullif(score, 3)'),$make('optional')]);}
    }else{
        $query->select('category')->selectRaw('sum(score) as total')->selectRaw('count(*) as count')->where('id','>',0);
        if($operation==='group'&&$not)$query->groupBy([$make("category || ''"),$make('length(category)')]);else $query->groupBy($make("category || ''"));
        if($operation!=='group'){
            $query->having('count',$or?'=':'>',$or?99:0);$prefix=$or?'orHaving':'having';
            if($operation==='having')$query->$prefix($make('sum(score)'),$not?'!=':'>=',3);
            elseif($operation==='having-short')$query->$prefix($make('sum(score)'),4);
            elseif($operation==='having-null'){$method=$prefix.($not?'NotNull':'Null');$query->$method($make('sum(score)'));}
            else {$method=$prefix.($not?'NotBetween':'Between');$query->$method($make('sum(score)'),[2,4]);}
        }
    }
    $cases[]=['kind'=>$kind,'expressionKind'=>$expressionKind,'operation'=>$operation,'or'=>$or,'not'=>$not,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'items'=>$query->orderBy($where?'id':'category')->get()->map(static fn($item)=>$item instanceof Illuminate\Database\Eloquent\Model?$item->getAttributes():(array)$item)->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
