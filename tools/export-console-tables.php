<?php
require $argv[3];
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-table'];
if(hash_file('sha256',$argv[1].'/TableTest.php')!==$spec['files']['Tests/Helper/TableTest.php']) throw new RuntimeException('Original table tests changed.');
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned table runtime changed: '.$file);
require $argv[1].'/TableTest.php';
use Symfony\Component\Console\Helper\{Table,TableCell,TableCellStyle,TableSeparator,TableStyle,Helper};
use Symfony\Component\Console\Tests\Helper\TableTest;
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('TERMINAL_EMULATOR'); putenv('KONSOLE_VERSION'); putenv('IDEA_INITIAL_DIRECTORY');
function descriptor($value) {
    if($value instanceof TableStyle) return ['kind'=>'tableStyle','padding'=>$value->getPaddingChar(),'padType'=>$value->getPadType(),'borders'=>$value->getBorderChars(),'crossings'=>$value->getCrossingChars(),'header'=>$value->getCellHeaderFormat(),'row'=>$value->getCellRowFormat(),'content'=>$value->getCellRowContentFormat(),'border'=>$value->getBorderFormat(),'headerTitle'=>$value->getHeaderTitleFormat(),'footerTitle'=>$value->getFooterTitleFormat(),'outside'=>$value->displayOutsideBorder()];
    if($value instanceof TableCell) return ['kind'=>$value instanceof TableSeparator?'separator':'cell','value'=>(string)$value,'rowSpan'=>$value->getRowspan(),'columnSpan'=>$value->getColspan(),'style'=>$value->getStyle()? $value->getStyle()->getOptions():null];
    if(is_array($value)) return array_map('descriptor',array_values($value));
    if($value instanceof Stringable && $value instanceof Traversable) return ['kind'=>'iterableText','value'=>(string)$value];
    if($value instanceof Stringable) return (string)$value;
    return $value;
}
$file=fopen($argv[2],'wb'); fwrite($file,"{\n\"reference\":\"Unchanged TableTest providers executed through the pinned renderer; native width/span/style scenarios.\",\n\"cases\":[\n"); $first=true;
$emit=function($headers,$rows,$style='default',$decorated=false,$orientation='default',$extra=[]) use ($file,&$first) {
    $entries=['set','add','each']; if($orientation==='default' && !array_diff(array_keys($extra),['columnStyles'])) $entries[]='command';
    foreach($entries as $entry) {
        $buffer=new Symfony\Component\Console\Output\BufferedOutput(32,$decorated); $table=new Table($buffer); $table->setHeaders($headers)->setStyle($style);
        if($entry==='set') $table->setRows($rows); elseif($entry==='add') $table->addRows($rows); else foreach($rows as $row) $table->addRow($row);
        if($orientation==='horizontal') $table->setHorizontal(); elseif($orientation==='vertical') $table->setVertical();
        if(array_key_exists('headerTitle',$extra)) $table->setHeaderTitle($extra['headerTitle']);
        if(array_key_exists('footerTitle',$extra)) $table->setFooterTitle($extra['footerTitle']);
        foreach($extra['maxWidths']??[] as $index=>$width) $table->setColumnMaxWidth($index,$width);
        foreach($extra['widths']??[] as $index=>$width) $table->setColumnWidth($index,$width);
        foreach($extra['columnStyles']??[] as $index=>$columnStyle) $table->setColumnStyle($index,$columnStyle);
        $error=null; try {if($entry==='command') {$command=new Illuminate\Console\Command(); $command->setOutput(new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer)); $command->table($headers,$rows,$style,$extra['columnStyles']??[]);} else $table->render();} catch(Throwable $failure) {$error=$failure->getMessage();}
        $extraDescriptor=$extra; if(isset($extra['columnStyles'])) $extraDescriptor['columnStyles']=(object)array_map('descriptor',$extra['columnStyles']);
        $row=['headers'=>descriptor($headers),'rows'=>descriptor($rows),'style'=>descriptor($style),'decorated'=>$decorated,'orientation'=>$orientation,'entry'=>$entry,'extra'=>(object)$extraDescriptor,'output'=>$buffer->fetch(),'error'=>$error,'newline'=>PHP_EOL];
        fwrite($file,($first?'':",\n").json_encode($row,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)); $first=false;
    }
};
try {
    foreach(TableTest::renderProvider() as $row) $emit($row[0],$row[1],$row[2],$row[4]??false);
    foreach(TableTest::provideRenderHorizontalTests() as [$headers,$rows]) $emit($headers,$rows,'default',false,'horizontal');
    foreach(TableTest::provideRenderVerticalTests() as $row) $emit($row[1],$row[2],$row[3]??'default',false,'vertical',['headerTitle'=>$row[4]??null,'footerTitle'=>$row[5]??null]);
    foreach(TableTest::provideCellStyles() as $row) $emit($row[1],$row[2],'default',$row[3],$row[4]??'default',['maxWidths'=>!empty($row[5])?[0=>$row[5]]:[]]);
    $books=[['99921-58-10-7','Divine Comedy','Dante Alighieri'],['9971-5-0210-0','A Tale of Two Cities','Charles Dickens'],['960-425-059-0','The Lord of the Rings','J. R. R. Tolkien'],['80-902734-1-6','And Then There Were None','Agatha Christie']];
    foreach(TableTest::provideTableCellsWithGraphemes() as [$rows]) $emit([],$rows);
    foreach(TableTest::renderSetTitle() as $row) $emit(['ISBN','Title','Author'],$books,$row[2],false,'default',['headerTitle'=>$row[0],'footerTitle'=>$row[1]]);
    foreach(['default','box','box-double','markdown','compact','borderless','symfony-style-guide'] as $style) foreach([false,true] as $decorated) foreach([0,4,8] as $width) {
        $rows=[[new TableCell("<info>one\ntwo",['rowspan'=>2,'style'=>new TableCellStyle(['align'=>'right','bg'=>'blue'])]),'日本語'],['😀'],new TableSeparator(),[new TableCell('joined',['colspan'=>2])]];
        $emit(['A','B'],$rows,$style,$decorated,'default',['maxWidths'=>$width?[0=>$width,1=>$width]:[]]);
    }
    foreach(['default','box-double','markdown'] as $style) foreach([false,true] as $decorated) {
        $emit(['A','B','C'],[[new TableCell("a\nb\nc",['rowspan'=>3,'colspan'=>2,'style'=>new TableCellStyle(['align'=>'right','bg'=>'blue'])]),'x'],['y'],['z']],$style,$decorated);
        $emit(['A','B'],[[new TableCell('abcdefghijklmnop',['colspan'=>2])],['x','y']],$style,$decorated,'default',['widths'=>[0=>3],'maxWidths'=>[1=>4]]);
        $emit(['A','B','C','D'],[[new TableCell('all',['colspan'=>4])],['one',new TableCell('two three',['colspan'=>2]),'four'],new TableSeparator(),['x','y','z','w']],$style,$decorated);
        $emit(['A','B'],[["first\r\nsecond\nthird\rlast",'right'],["C:\\",'\\<info\\>literal']],$style,$decorated,'default',['maxWidths'=>[0=>6]]);
        $emit(['A','B'],[[new TableCell("<fg=default;bg=default>a\nb",['rowspan'=>2,'style'=>new TableCellStyle(['bg'=>'blue'])]),'x'],['y']],$style,$decorated);
        $emit(['A','B'],[['title','value']],$style,$decorated,'default',['headerTitle'=>'日本語 é very long title','footerTitle'=>'0','widths'=>[0=>4,1=>4]]);
        $column=(new TableStyle())->setPadType(STR_PAD_BOTH)->setPaddingChar('_')->setCellRowContentFormat('[%s]');
        $emit(['A','B'],[['日本','small'],['😀','longer']],$style,$decorated,'default',['columnStyles'=>[0=>$column],'widths'=>[0=>8]]);
    }
    $zero=(new TableStyle())->setPaddingChar('0')->setPadType(STR_PAD_LEFT)->setCellRowContentFormat('%s');
    $emit(['7'],[[123]],$zero);
    $emit(['A'],[[[]]]);
    $iterableText=new class implements Stringable,IteratorAggregate {public function __toString(): string {return '<info>iterable</info>';} public function getIterator(): Traversable {yield 1;}};
    $emit([$iterableText,'B'],[[$iterableText,'value']]);
    fwrite($file,"\n],\"programs\":[\n"); $firstProgram=true;
    foreach([false,true] as $sectionMode) foreach([false,true] as $decorated) foreach(['default','box-double','markdown'] as $style) {
        $stream=fopen('php://memory','w+'); $formatter=new Symfony\Component\Console\Formatter\OutputFormatter($decorated); $sections=[];
        $output=$sectionMode?new Symfony\Component\Console\Output\ConsoleSectionOutput($stream,$sections,32,$decorated,$formatter):new Symfony\Component\Console\Output\StreamOutput($stream,32,$decorated,$formatter);
        $other=$sectionMode?new Symfony\Component\Console\Output\ConsoleSectionOutput($stream,$sections,32,$decorated,$formatter):null;
        $table=(new Table($output))->setStyle($style)->setHeaders(['A','B'])->setRows([['one','two']]); $frames=[];
        $actions=$sectionMode?[['render'],['other','sibling'],['append',['x','y']],['append',['much longer 日本','z']],['clear'],['append',['after','clear']],['prefix'],['append',['after','prefix']]]:[['render'],['row','named',['three','four']],['row',0,['updated','two']],['render'],['width',0,8],['max',1,3],['render'],['widths',[2,3]],['rows',[[new TableCell('span',['colspan'=>2])],['a','b']]],['render']];
        foreach($actions as $action) {
            $error=null; try {match($action[0]) {'render'=>$table->render(),'other'=>$other->writeln($action[1]),'append'=>$table->appendRow($action[1]),'clear'=>$output->clear(),'prefix'=>$output->write('prefix'),'row'=>$table->setRow($action[1],$action[2]),'width'=>$table->setColumnWidth($action[1],$action[2]),'max'=>$table->setColumnMaxWidth($action[1],$action[2]),'widths'=>$table->setColumnWidths($action[1]),'rows'=>$table->setRows($action[1])};} catch(Throwable $failure) {$error=$failure->getMessage();}
            rewind($stream); $text=stream_get_contents($stream); ftruncate($stream,0); rewind($stream);
            $frames[]=['action'=>descriptor($action),'output'=>$text,'error'=>$error,'content'=>$sectionMode?[$output->getContent(),$other->getContent()]:null];
        }
        fclose($stream); $program=compact('sectionMode','decorated','style','frames')+['newline'=>PHP_EOL];
        fwrite($file,($firstProgram?'':",\n").json_encode($program,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)); $firstProgram=false;
    }
    fwrite($file,"\n],\"helperCases\":[\n"); $firstHelper=true;
    foreach(['array','arrayable','collection','nestedCollection'] as $kind) foreach(['default','box-double','markdown'] as $style) foreach([false,true] as $decorated) foreach([false,true] as $objectStyle) {
        $rows=['first'=>['left'=>'<info>日本</info>','right'=>'one'],'second'=>['left'=>'😀','right'=>'two']];
        $input=match($kind) {
            'array'=>$rows,
            'arrayable'=>new class($rows) implements Illuminate\Contracts\Support\Arrayable,IteratorAggregate {
                public function __construct(private array $rows) {} public function toArray() {return $this->rows;}
                public function getIterator(): Traversable {throw new LogicException('Array conversion must precede iteration.');}
            },
            'collection'=>new Illuminate\Support\Collection($rows),
            'nestedCollection'=>new Illuminate\Support\Collection(array_map(static fn($row)=>new Illuminate\Support\Collection($row),$rows)),
        };
        $buffer=new Symfony\Component\Console\Output\BufferedOutput(32,$decorated); $command=new Illuminate\Console\Command();
        $command->setOutput(new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer));
        $command->table(['Name','Value'],$input,$objectStyle?clone Table::getStyleDefinition($style):$style,[0=>'compact']);
        $case=compact('kind','style','decorated','objectStyle')+['output'=>$buffer->fetch(),'newline'=>PHP_EOL];
        fwrite($file,($firstHelper?'':",\n").json_encode($case,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)); $firstHelper=false;
    }
    fwrite($file,"\n]}\n");
} finally {fclose($file);}
