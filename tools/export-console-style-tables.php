<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['console-style-tables'];
if(hash_file('sha256',$argv[1].'/SymfonyStyleTest.php')!==$spec['files']['Tests/Style/SymfonyStyleTest.php']) throw new RuntimeException('Original style tests changed.');
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned style table runtime changed: '.$file);
use Symfony\Component\Console\Helper\{Table,TableCell,TableSeparator};
use Symfony\Component\Console\Output\{ConsoleOutput,BufferedOutput,StreamOutput};
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('COLUMNS=80');putenv('LINES=30');putenv('TERMINAL_EMULATOR');putenv('KONSOLE_VERSION');putenv('IDEA_INITIAL_DIRECTORY');
$describe=static function($value) use(&$describe) {
    if($value instanceof TableSeparator) return ['kind'=>'separator'];
    if($value instanceof TableCell) return ['kind'=>'cell','value'=>(string)$value,'rowSpan'=>$value->getRowspan(),'columnSpan'=>$value->getColspan()];
    if(is_array($value)) return array_is_list($value)?array_map($describe,$value):['kind'=>'map','entries'=>array_map(static fn($key)=>[$key,$describe($value[$key])],array_keys($value))];
    return $value;
};
$cases=[];
$emit=static function(string $operation,array $headers,array $rows,bool $decorated=false,int $verbosity=32,bool $channel=false,?string $prefix=null,bool $after=false,array $extra=[]) use(&$cases,$describe) {
    $stream=fopen('php://memory','w+');
    $buffer=$channel?new ConsoleOutput($verbosity,$decorated):new StreamOutput($stream,$verbosity,$decorated);
    if($channel) (new ReflectionProperty(StreamOutput::class,'stream'))->setValue($buffer,$stream);
    $output=new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer);
    if($prefix!==null)$output->write($prefix);
    $initial=Table::getStyleDefinition('symfony-style-guide')->getCellHeaderFormat();$table=null;
    if($operation==='definitionList') $output->definitionList(...$headers);
    elseif($operation==='table') $output->table($headers,$rows);
    elseif($operation==='horizontalTable') $output->horizontalTable($headers,$rows);
    else {
        $table=$output->createTable()->setHeaders($headers)->setRows($rows);
        if(isset($extra['verbosity'])) $output->setVerbosity($extra['verbosity']);
        if(isset($extra['infoColor'])) $output->getFormatter()->setStyle('info',new Symfony\Component\Console\Formatter\OutputFormatterStyle($extra['infoColor']));
        if($extra['replaceFormatter']??false) $output->setFormatter(new Symfony\Component\Console\Formatter\OutputFormatter($decorated,['info'=>new Symfony\Component\Console\Formatter\OutputFormatterStyle('red')]));
        if($extra['horizontal']??false) $table->setHorizontal();
        if(isset($extra['maxWidth'])) $table->setColumnMaxWidth(0,$extra['maxWidth']);
        $table->render();
        if(isset($extra['append'])) $table->appendRow($extra['append']);
    }
    if($after)$output->text('after');
    rewind($stream);$text=stream_get_contents($stream);fclose($stream);
    $cases[]=['operation'=>$operation,'headers'=>$describe($headers),'rows'=>$describe($rows),'decorated'=>$decorated,'verbosity'=>$verbosity,'channel'=>$channel,'prefix'=>$prefix,'after'=>$after,'extra'=>(object)$describe($extra),'output'=>$text,'count'=>$output->newLinesWritten(),'written'=>$output->newLineWritten(),'registryHeader'=>Table::getStyleDefinition('symfony-style-guide')->getCellHeaderFormat(),'initialHeader'=>$initial,'tableHeader'=>$table?->getStyle()->getCellHeaderFormat(),'newline'=>PHP_EOL];
};
$definitions=[[],[['foo'=>'bar'],new TableSeparator(),'this is a title',new TableSeparator(),['foo2'=>'bar2']],['Title',['name'=>'Ada'],['empty'=>null],['flag'=>false]], [['first'=>'one','ignored'=>'two'],[7=>'numeric']], [[],[''=>'empty key']], [new TableSeparator(),['日本語'=>'👩‍💻 value'],new TableSeparator()], ['Heading only'], [['lines'=>"one\ntwo"],['markup'=>'<info>green</info>']]];
foreach($definitions as $list) foreach([false,true] as $decorated) foreach([false,true] as $channel) foreach([8,16,32,256] as $verbosity) $emit('definitionList',$list,[],$decorated,$verbosity,$channel);
$tables=[[['Name','Role'],[['Ada','Developer'],['Grace','Engineer']]], [['a','b','c','d'],[[1,2,3],[4,5],[7,8,9]]], [[],[]], [['A','B'],[[null,'tail'],['long text','line\nbreak']]], [[new TableCell('Group',['colspan'=>2])],[['one','two'],new TableSeparator(),['three','four']]], [['日本語','Emoji'],[['value','👩‍💻']]]];
foreach($tables as [$headers,$rows]) foreach(['table','horizontalTable','create'] as $operation) foreach([false,true] as $decorated) foreach([false,true] as $channel) $emit($operation,$headers,$rows,$decorated,32,$channel);
foreach(['table','horizontalTable','create','definitionList'] as $operation) foreach([null,'',"prefix","prefix\n"] as $prefix) foreach([false,true] as $after) $emit($operation,$operation==='definitionList'?[['key'=>'value']]:['Name'],[['Ada']],true,32,false,$prefix,$after);
foreach([false,true] as $channel) foreach([false,true] as $decorated) foreach([8,32,256] as $verbosity) $emit('create',['A'],[['one']],$decorated,32,$channel,extra:['verbosity'=>$verbosity,'infoColor'=>'red']);
foreach([false,true] as $decorated) $emit('create',['A'],[['one']],$decorated,32,true,extra:['append'=>['two']]);
foreach([false,true] as $channel) foreach([false,true] as $decorated) $emit('create',['A'],[['one']],$decorated,32,$channel,extra:['replaceFormatter'=>true]);
$emit('create',['long header','B'],[['first','second']],true,extra:['horizontal'=>true,'maxWidth'=>5]);
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
