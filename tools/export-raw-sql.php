<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['raw-sql'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);


// DatabaseQueryBuilderTest::testToRawSql, expanded through the pinned SQLite grammar.
class RawSqlUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$values=['text'=>"O'Reilly",'unicode'=>"caf\u{00e9} \u{1f418}",'tokens'=>'@p0 ? -- /* */','empty'=>'','integer'=>-123,'large'=>9223372036854775807,'float'=>1.25,'true'=>true,'false'=>false,'null'=>null,'date'=>new DateTimeImmutable('2001-02-03 04:05:06')];
$cases=[];
foreach(['raw','model'] as $kind)foreach(['where','select','from','having','union','callback'] as $shape)foreach($values as $type=>$value){
    $q=$kind==='raw'?$db->table('users'):RawSqlUser::query();
    switch($shape){
        case 'where':$q->where('value','=',$value);break;
        case 'select':$q->selectRaw('? as supplied, \'? @p0\' as literal',[$value])->where('id',2);break;
        case 'from':$q->fromSub($db->table('users')->where('value','=',$value),'users')->where('id',2);break;
        case 'having':$q->select('name')->selectRaw('count(*) as total')->groupBy('name')->having('name','=',$value)->orderByRaw('coalesce(?, 0)',[7]);break;
        case 'union':$q->where('id',1)->unionAll($db->table('users')->where('value','=',$value))->orderBy('id');break;
        case 'callback':$q->beforeQuery(fn($raw)=>$raw->where('value','=',$value));break;
    }
    $cases[]=['kind'=>$kind,'shape'=>$shape,'type'=>$type,'sql'=>$q->toRawSql()];
}
file_put_contents($argv[2],json_encode(['binary'=>$db->escape(hex2bin('0027ff'),true),'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
