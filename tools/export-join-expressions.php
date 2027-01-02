<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['join-expressions'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);


// DatabaseQueryBuilderTest::testJoinsWithNestedConditions, testJoinWhereNull,
// testJoinWhereNotNull, testJoinWhereIn, testJoinWhereNotIn and testJoinWithNestedOnCondition.
class JoinExpressionUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
class JoinExpressionCondition implements Illuminate\Contracts\Database\Query\ConditionExpression {public function getValue(Illuminate\Database\Grammar $grammar){return 'profiles.score is not null';}}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key,score integer)');$db->statement('insert into users values (1,1),(2,2),(3,null)');$db->statement('create table profiles (id integer primary key,user_id integer,score integer)');$db->statement('insert into profiles values (1,1,2),(2,1,3),(3,2,null),(4,9,4)');$cases=[];
foreach(['raw','model'] as $kind)foreach(['inner','left'] as $joinKind)foreach([false,true] as $or)foreach(['=','>='] as $comparison)foreach(['on-left','on-right','on-both','where','rhs-expression','condition','null','not-null','membership','not-membership','nested'] as $shape){
    $query=$kind==='raw'?$db->table('users'):JoinExpressionUser::query();
    $query->join('profiles',function($join)use($db,$shape,$or,$comparison){
        $join->on('users.id','=','profiles.user_id');$method=$or?'orWhere':'where';$on=$or?'orOn':'on';
        switch($shape){
            case 'on-left':$join->$on($db->raw('coalesce(users.score, 0) + 1'),$comparison,'profiles.score');break;
            case 'on-right':$join->$on('users.score',$comparison,$db->raw('coalesce(profiles.score, 0) - 1'));break;
            case 'on-both':$join->$on($db->raw('coalesce(users.score, 0) + 1'),$comparison,$db->raw('coalesce(profiles.score, 0)'));break;
            case 'where':$join->$method($db->raw('coalesce(profiles.score, 0)'),$comparison,2);break;
            case 'rhs-expression':$join->$method('profiles.score',$comparison,$db->raw('users.score + 1'));break;
            case 'condition':$join->$method(new JoinExpressionCondition());break;
            case 'null':$method=$or?'orWhereNull':'whereNull';$join->$method($db->raw('nullif(profiles.score, 2)'));break;
            case 'not-null':$method=$or?'orWhereNotNull':'whereNotNull';$join->$method($db->raw('nullif(profiles.score, 2)'));break;
            case 'membership':case 'not-membership':$method=($or?'orWhere':'where').($shape==='not-membership'?'NotIn':'In');$join->$method($db->raw('coalesce(profiles.score, 0)'),[0,$db->raw('3')]);break;
            case 'nested':$join->$method(function($nested)use($db,$comparison){$nested->on($db->raw('coalesce(users.score, 0) + 1'),$comparison,'profiles.score')->orWhere($db->raw('coalesce(profiles.score, 0)'),2);});break;
        }
    },type:$joinKind)->where('users.id','>',0)->select('users.id as user_id','profiles.id as profile_id');
    $cases[]=['kind'=>$kind,'join'=>$joinKind,'or'=>$or,'comparison'=>$comparison,'shape'=>$shape,'sql'=>$query->toRawSql(),'bindings'=>$query->getBindings(),'rows'=>$query->orderBy('user_id')->orderBy('profile_id')->get()->map(fn($r)=>$r instanceof Illuminate\Database\Eloquent\Model?$r->getAttributes():(array)$r)->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
