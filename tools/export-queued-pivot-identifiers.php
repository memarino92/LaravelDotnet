<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queued-pivot-identifiers']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class Assertions {public function assertEquals($expected,$actual){if($expected!=$actual)throw new \RuntimeException('Original pivot equality failed.');$GLOBALS['assertions'][]=['equals',$actual];}}
class_alias(Assertions::class,'Illuminate\Tests\Integration\Database\DatabaseTestCase');require $argv[1].'/EloquentPivotSerializationTest.php';
$cases=[];
foreach(['testPivotCanBeSerializedAndRestored','testMorphPivotCanBeSerializedAndRestored','testCollectionOfPivotsCanBeSerializedAndRestored','testCollectionOfMorphPivotsCanBeSerializedAndRestored']as$method){
 $capsule=new \Illuminate\Database\Capsule\Manager;$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
 foreach(['CREATE TABLE users (id INTEGER PRIMARY KEY AUTOINCREMENT,email TEXT,created_at TEXT,updated_at TEXT)','CREATE TABLE projects (id INTEGER PRIMARY KEY AUTOINCREMENT,name TEXT,created_at TEXT,updated_at TEXT)','CREATE TABLE tags (id INTEGER PRIMARY KEY AUTOINCREMENT,name TEXT,created_at TEXT,updated_at TEXT)','CREATE TABLE project_users (user_id INTEGER,project_id INTEGER)','CREATE TABLE taggables (tag_id INTEGER,taggable_id INTEGER,taggable_type TEXT)']as$sql)$db->statement($sql);
 $assertions=[];(new \Illuminate\Tests\Integration\Database\EloquentPivotSerializationTest)->$method();$cases[]=['source'=>$method,'assertions'=>$assertions,'projectUsers'=>$db->table('project_users')->get()->map(fn($row)=>(array)$row)->all(),'taggables'=>$db->table('taggables')->get()->map(fn($row)=>(array)$row)->all()];
}

foreach([false,true]as$morph)foreach([null,0,7,'0']as$primary){
 $pivot=$morph?new \Illuminate\Tests\Integration\Database\PivotSerializationTestTagAttachment:new \Illuminate\Tests\Integration\Database\PivotSerializationTestCollaborator;
 $pivot->setPivotKeys('project_id','user_id')->setRawAttributes(['project_id'=>1,'user_id'=>2]);
 if($morph)$pivot->setMorphType('kind')->setMorphClass('project');
 if($primary!==null)$pivot->id=$primary;
 $cases[]=['source'=>'identity-values','morph'=>$morph,'primary'=>$primary,'identity'=>$pivot->getQueueableId()];
}
$db->statement('INSERT INTO project_users VALUES(1,1),(2,1)');
$first=(new \Illuminate\Tests\Integration\Database\PivotSerializationTestCollaborator)->setPivotKeys('project_id','user_id')->setRawAttributes(['project_id'=>1,'user_id'=>1]);
$second=(new \Illuminate\Tests\Integration\Database\PivotSerializationTestCollaborator)->setPivotKeys('project_id','user_id')->setRawAttributes(['project_id'=>1,'user_id'=>2]);
$missing=(new \Illuminate\Tests\Integration\Database\PivotSerializationTestCollaborator)->setPivotKeys('project_id','user_id')->setRawAttributes(['project_id'=>1,'user_id'=>99]);
$wrapper=new \Illuminate\Tests\Integration\Database\PivotSerializationTestCollectionClass(new \Illuminate\Database\Eloquent\Collection([$second,$missing,$first,$second]));
$restored=unserialize(serialize($wrapper));$cases[]=['source'=>'collection-order','userIds'=>$restored->pivots->pluck('user_id')->all()];
file_put_contents($argv[2],json_encode(['reference'=>'All four original EloquentPivotSerializationTest methods with native SQLite and assertions','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
