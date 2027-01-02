<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['sqlite-bitwise'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original bitwise tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned bitwise runtime changed: '.$path);
// DatabaseQueryBuilderTest::testBitwiseOperators, executed with SQLite-supported operators.
class BitwiseFlag extends Illuminate\Database\Eloquent\Model {protected $table='flags';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table flags (id integer primary key, category text, bits integer, mask integer)');$db->statement("insert into flags values (1,'A',-1,1),(2,'A',0,2),(3,'B',1,3),(4,'B',2,1),(5,'C',3,2),(6,'C',8,64),(7,'D',null,1),(8,'E',-9223372036854775808,1),(9,'E',9223372036854775807,0)");
$cases=[];
foreach(['raw','model'] as $kind)foreach(['where','where-not','where-column','having'] as $clause)foreach(['&','|','<<','>>'] as $operator)foreach([false,true] as $or)foreach(['bound','expression'] as $rhs)foreach($clause==='where-column'?[null]:[0,1,3,-1,64] as $mask){
    $query=$kind==='raw'?$db->table('flags'):BitwiseFlag::query();
    if($clause==='having'){
        $query->select('category')->selectRaw('max(bits) as aggregate_bits')->selectRaw('count(*) as total')->groupBy('category')->having('total',$or?'=':'>',$or?99:0);
        $method=$or?'orHaving':'having';$query->$method('aggregate_bits',$operator,$rhs==='expression'?$db->raw((string)$mask):$mask);
    }else{
        $query->where('id',$or?'=':'>',$or?2:0);
        if($clause==='where-column'){$method=$or?'orWhereColumn':'whereColumn';$query->$method('bits',$operator,$rhs==='expression'?$db->raw('mask'):'mask');}
        else {$method=$or?($clause==='where-not'?'orWhereNot':'orWhere'):($clause==='where-not'?'whereNot':'where');$query->$method('bits',$operator,$rhs==='expression'?$db->raw((string)$mask):$mask);}
    }
    $cases[]=['kind'=>$kind,'clause'=>$clause,'operator'=>$operator,'or'=>$or,'rhs'=>$rhs,'mask'=>$mask,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'items'=>$query->orderBy($clause==='having'?'category':'id')->get()->map(static fn($item)=>$item instanceof Illuminate\Database\Eloquent\Model?$item->getAttributes():(array)$item)->all()];
}
$errors=[];
foreach(['raw','model'] as $kind)foreach(['where','having'] as $clause)foreach(['&','|','<<','>>'] as $operator){
    $query=$kind==='raw'?$db->table('flags'):BitwiseFlag::query();$query->where('id',1);$before=$query->toSql();
    try{$query->$clause('bits',$operator,null);throw new RuntimeException('Expected null operand rejection.');}catch(InvalidArgumentException $error){$errors[]=['kind'=>$kind,'clause'=>$clause,'operator'=>$operator,'message'=>$error->getMessage(),'before'=>$before,'after'=>$query->toSql()];}
}
file_put_contents($argv[2],json_encode(['cases'=>$cases,'errors'=>$errors],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
