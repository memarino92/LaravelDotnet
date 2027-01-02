<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['console-helper-trees'];
foreach($spec['files'] as $path=>$hash) {if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original tree tests changed.');require_once $argv[1].'/'.basename($path);}
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned tree runtime changed: '.$path);
use Symfony\Component\Console\Helper\{TreeHelper,TreeNode,TreeStyle};
use Symfony\Component\Console\Output\{BufferedOutput,StreamOutput,ConsoleOutput};
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('COLUMNS=80');putenv('LINES=30');putenv('TERMINAL_EMULATOR');putenv('KONSOLE_VERSION');putenv('IDEA_INITIAL_DIRECTORY');
$rootProperty=new ReflectionProperty(TreeHelper::class,'node');
$native=(new ReflectionMethod(Symfony\Component\Console\Tests\Helper\TreeStyleTest::class,'createTree'))->invoke(null,new BufferedOutput());
$originalRoot=$rootProperty->getValue($native);$identities=new SplObjectStorage;$graph=[];
$encodeNode=static function(TreeNode $node) use(&$encodeNode,&$graph,$identities) {
    if(isset($identities[$node]))return ['ref'=>$identities[$node]];
    $id='n'.count($identities);$identities[$node]=$id;$graph[$id]=['id'=>$id,'value'=>$node->getValue(),'children'=>[]];
    foreach($node->getChildren() as $child)$graph[$id]['children'][]=$encodeNode($child);
    return ['ref'=>$id];
};
$originalRef=$encodeNode($originalRoot);$originalGraph=array_values($graph);
function decodeTreeValue($value,array $nodes) {
    if(!is_array($value))return $value;
    if(isset($value['ref']))return $nodes[$value['ref']];
    if(isset($value['map'])) {$result=[];foreach($value['map'] as [$key,$entry])$result[$key]=decodeTreeValue($entry,$nodes);return $result;}
    return array_map(static fn($entry)=>decodeTreeValue($entry,$nodes),$value);
}
$cases=[];
$emit=static function(array $description,string $styleName='default',bool $decorated=false,int $verbosity=32,string $operation='helper',bool $channel=false) use(&$cases,$rootProperty) {
    $calls=[];$nodes=[];
    foreach($description['graph']??[] as $node)$nodes[$node['id']]=new TreeNode($node['value']);
    foreach($description['graph']??[] as $node)foreach($node['children']??[] as $child) {
        if(is_string($child))$nodes[$node['id']]->addChild($child);
        elseif(isset($child['ref']))$nodes[$node['id']]->addChild($nodes[$child['ref']]);
        else {$nodes[$node['id']]->addChild(static function()use($child,$nodes,&$calls) {
            $name=$child['name'];$calls[]=$name.':start';
            try {foreach($child['factory'] as $entry) {$calls[]=$name.':yield:'.($entry['ref']??$entry['value']);yield isset($entry['ref'])?$nodes[$entry['ref']]:new TreeNode($entry['value']);}$calls[]=$name.':end';}
            finally {$calls[]=$name.':close';}
        });}
    }
    $root=decodeTreeValue($description['root']??null,$nodes);$values=decodeTreeValue($description['values']??[],$nodes);
    $style=$styleName==='custom'?new TreeStyle('END+ ','END- ','LEFT ','MID+ ','MID- ','RIGHT '):TreeStyle::{$styleName}();
    $stream=fopen('php://memory','w+');$buffer=$channel?new ConsoleOutput($verbosity,$decorated):new StreamOutput($stream,$verbosity,$decorated);
    if($channel)(new ReflectionProperty(StreamOutput::class,'stream'))->setValue($buffer,$stream);
    $io=new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer);
    if(array_key_exists('prefix',$description))$io->write($description['prefix']);
    $tree=$operation==='helper'?TreeHelper::createTree($buffer,$root,$values,$style):$io->createTree($values,is_string($root)?$root:'');
    $treeRoot=$rootProperty->getValue($tree);$frames=[];
    $record=static function(string $action,?string $error=null,$value=null)use(&$frames,&$calls,$stream,$io,$operation) {
        rewind($stream);$output=stream_get_contents($stream);ftruncate($stream,0);rewind($stream);
        $frames[]=compact('action','error','value','output')+['calls'=>$calls,'count'=>$operation==='helper'?null:$io->newLinesWritten(),'written'=>$operation==='helper'?null:$io->newLineWritten()];
    };
    $record('create');
    foreach($description['actions']??['render'] as $action) {
        $error=null;$value=null;
        try {switch($action) {
            case 'render':$tree->render();break;
            case 'count':$value=count($treeRoot);break;
            case 'children':$value=array_map(static fn($node)=>$node->getValue(),iterator_to_array($treeRoot->getChildren(),false));break;
            case 'append':$treeRoot->addChild('Appended');break;
            case 'after':$io->text('after');break;
            case 'dispose':unset($tree);gc_collect_cycles();break;
        }}catch(Throwable $failure){$error=$failure->getMessage();}
        $record($action,$error,$value);
    }
    fclose($stream);
    $cases[]=compact('description','styleName','decorated','verbosity','operation','channel','frames')+['newline'=>PHP_EOL];
};
foreach(['default','box','boxDouble','compact','light','minimal','rounded','custom'] as $style)foreach([false,true] as $decorated)foreach([8,16,32,256] as $verbosity)$emit(['graph'=>$originalGraph,'root'=>$originalRef],$style,$decorated,$verbosity);
$graphs=[[],[['id'=>'r','value'=>'Root','children'=>['one','two']]], [['id'=>'r','value'=>'Root','children'=>[['ref'=>'r']]]], [['id'=>'r','value'=>'Root','children'=>[['ref'=>'a'],['ref'=>'a']]],['id'=>'a','value'=>'Shared']], [['id'=>'r','value'=>'Root','children'=>[['ref'=>'a']]],['id'=>'a','value'=>'A','children'=>[['ref'=>'b']]],['id'=>'b','value'=>'B','children'=>[['ref'=>'a']]]], [['id'=>'r','value'=>'<info>Root</info>','children'=>["one\ntwo","日本語\r\n👩‍💻","trailing\\"]]], [['id'=>'r','value'=>'Root','children'=>[['name'=>'root','factory'=>[['ref'=>'a'],['value'=>'Sibling']]]]],['id'=>'a','value'=>'Child','children'=>[['name'=>'leaves','factory'=>[['value'=>'Leaf']]]]]], [['id'=>'r','value'=>'Root','children'=>[['name'=>'empty','factory'=>[]]]]]];
foreach($graphs as $graph)foreach([false,true] as $decorated)foreach(['default','custom'] as $style)$emit(['graph'=>$graph,'root'=>$graph?['ref'=>'r']:null,'actions'=>['count','children','render','render','dispose']],$style,$decorated);
$deep=[];for($i=0;$i<=10;$i++)$deep[]=['id'=>'n'.$i,'value'=>$i?'Level '.$i:'Root','children'=>$i===10?[]:[['ref'=>'n'.($i+1)]]];$emit(['graph'=>$deep,'root'=>['ref'=>'n0']]);
$wide=[['id'=>'r','value'=>'Root','children'=>array_map(static fn($i)=>'Child '.$i,range(1,100))]];$emit(['graph'=>$wide,'root'=>['ref'=>'r']]);
$values=[[],['child1','child2'],['map'=>[['child1','leaf'],['nested',['child A',['map'=>[['deeper',['end']]]]]],['last','finish']]],[['nested array'],[1,2,true,false]],['map'=>[['empty',[]],['markup',['<info>green</info>']]]]];
foreach($values as $value)foreach([false,true] as $decorated)foreach([false,true] as $channel)foreach(['helper','style'] as $operation)$emit(['root'=>'root','values'=>$value,'actions'=>['render','after']],decorated:$decorated,operation:$operation,channel:$channel);
foreach([[],[['ref'=>'a']]] as $children)$emit(['graph'=>[['id'=>'r','value'=>'Root','children'=>$children],['id'=>'a','value'=>'A']],'root'=>['ref'=>'r'],'actions'=>['append','render','dispose']]);
$emit(['graph'=>[['id'=>'r','value'=>'Root','children'=>[['name'=>'held','factory'=>[['value'=>'Pending'],['value'=>'Later']]]]]],'root'=>['ref'=>'r'],'actions'=>['dispose']]);
file_put_contents($argv[2],json_encode(['reference'=>'Original TreeStyleTest graph, native helper/node/style comparisons and style-guide integration.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
