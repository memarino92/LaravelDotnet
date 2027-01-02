<?php
require $argv[3];
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['console-table-models']['files'] as $file=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($file))!==$hash) throw new RuntimeException('Original table source tests changed.');
$specs=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR);
foreach(['console-table-style','console-formatter'] as $suite) foreach($specs[$suite]['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned table model runtime changed: '.$file);
use Symfony\Component\Console\Helper\TableCell;
use Symfony\Component\Console\Helper\TableCellStyle;
use Symfony\Component\Console\Helper\TableSeparator;
use Symfony\Component\Console\Helper\TableStyle;
function cellStyleState(TableCellStyle $style): array {
    $warnings=[]; $error=null; $padding=null;
    set_error_handler(static function($severity,$message) use (&$warnings) {$warnings[]=$message; return true;});
    try {$padding=$style->getPadByAlign();} catch(Throwable $exception) {$error=$exception->getMessage();} finally {restore_error_handler();}
    return ['options'=>(object)$style->getOptions(),'tags'=>(object)$style->getTagOptions(),'padding'=>$padding,'cellFormat'=>$style->getCellFormat(),'paddingError'=>$error,'warnings'=>$warnings];
}
function tableStyleState(TableStyle $style): array {
    return ['padding'=>$style->getPaddingChar(),'padType'=>$style->getPadType(),'borders'=>$style->getBorderChars(),'crossings'=>$style->getCrossingChars(),'cross'=>$style->getCrossingChar(),'header'=>$style->getCellHeaderFormat(),'row'=>$style->getCellRowFormat(),'content'=>$style->getCellRowContentFormat(),'border'=>$style->getBorderFormat(),'headerTitle'=>$style->getHeaderTitleFormat(),'footerTitle'=>$style->getFooterTitleFormat(),'outside'=>$style->displayOutsideBorder()];
}
$styleCases=[];
foreach([[],['fg'=>'red'],['fg'=>null,'bg'=>null,'options'=>''],['options'=>'bold','align'=>'center'],['align'=>'right','cellFormat'=>'[%s]'],['align'=>null],['align'=>'wrong'],['wrong_key'=>null],['wrong_key'=>0,'extra'=>false],['FG'=>'red'],['fg'=>'0','bg'=>'0','options'=>'0'],['bg'=>'#123','align'=>'left'],['cellFormat'=>false]] as $options) {
    $result=null; $error=null;
    try {$result=cellStyleState(new TableCellStyle($options));} catch(Throwable $exception) {$error=$exception->getMessage();}
    $styleCases[]=['options'=>(object)$options,'result'=>$result,'error'=>$error];
}
$cells=[];
$values=['','hello','日本',123,123.456,true,false,['kind'=>'stringable','text'=>'object'],['kind'=>'stringable-iterable','text'=>'<info>object</info>']];
$optionSets=[[],['rowspan'=>3,'colspan'=>2],['rowspan'=>0,'colspan'=>-1],['rowspan'=>null,'colspan'=>2.9],['rowspan'=>'2foo','colspan'=>'-3'],['rowspan'=>false,'colspan'=>true],['rowspan'=>[],'colspan'=>[1]],['style'=>['$style'=>['fg'=>'red','align'=>'right']]],['style'=>'red'],['extra'=>1],['style'=>null]];
foreach($values as $valueSpec) foreach($optionSets as $optionSpec) foreach([false,true] as $separator) {
    if($separator && $valueSpec!=='') continue;
    $value=is_array($valueSpec)?($valueSpec['kind']==='stringable-iterable'?new class('<info>object</info>') extends TableCell implements IteratorAggregate {public function getIterator(): Traversable {yield 1;}}:new class implements Stringable {public function __toString(): string {return 'object';}}):$valueSpec;
    $options=$optionSpec;
    if(is_array($options['style']??null) && isset($options['style']['$style'])) $options['style']=new TableCellStyle($options['style']['$style']);
    $result=null; $error=null;
    try {$cell=$separator?new TableSeparator($options):new TableCell($value,$options); $formatter=new Symfony\Component\Console\Formatter\OutputFormatter(false); $result=['value'=>(string)$cell,'rows'=>$cell->getRowspan(),'columns'=>$cell->getColspan(),'style'=>$cell->getStyle()?cellStyleState($cell->getStyle()):null,'separator'=>$cell instanceof TableSeparator,'formatted'=>$formatter->format($cell),'formattedValue'=>$formatter->format($value)];} catch(Throwable $exception) {$error=$exception->getMessage();}
    $cells[]=['value'=>$valueSpec,'options'=>(object)$optionSpec,'separator'=>$separator,'result'=>$result,'error'=>$error];
}
$styles=[new TableStyle(),null]; $states=[];
$actions=[['snapshot',0],['padding',0,'0'],['padding',0,''],['pad',0,31],['horizontal',0,'═',null],['vertical',0,'║','│'],['default-cross',0,'0'],['crossings',0,['+','1','2','3','4','5','6','7','8']],['clone',1],['crossings',1,['A','B','C','D','E','F','G','H','I','J','K','L']],['formats',1],['outside',0,false],['pad',1,2]];
foreach($actions as $action) {
    $error=null;
    try { $style=$styles[$action[1]]; match($action[0]) {
        'snapshot'=>null, 'padding'=>$style->setPaddingChar($action[2]), 'pad'=>$style->setPadType($action[2]), 'horizontal'=>$style->setHorizontalBorderChars($action[2],$action[3]), 'vertical'=>$style->setVerticalBorderChars($action[2],$action[3]), 'default-cross'=>$style->setDefaultCrossingChar($action[2]), 'crossings'=>$style->setCrossingChars(...$action[2]), 'clone'=>$styles[1]=clone $styles[0],
        'formats'=>$style->setCellHeaderFormat('H:%s')->setCellRowFormat('R:%s')->setCellRowContentFormat('[%s]')->setBorderFormat('B:%s')->setHeaderTitleFormat('T:%s')->setFooterTitleFormat('F:%s'), 'outside'=>$style->setDisplayOutsideBorder($action[2]),
    }; } catch(Throwable $exception) {$error=$exception->getMessage();}
    $states[]=compact('action','error')+['styles'=>array_map(static fn($style)=>$style?tableStyleState($style):null,$styles)];
}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned table model/style sources and unchanged original test contracts, plus native construction and mutation programs.','cellStyles'=>$styleCases,'cells'=>$cells,'program'=>$states],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
