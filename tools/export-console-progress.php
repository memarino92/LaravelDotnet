<?php
require $argv[3];
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-progress'];
if(hash_file('sha256',$argv[1].'/ProgressBarTest.php')!==$spec['files']['Tests/Helper/ProgressBarTest.php']) throw new RuntimeException('Original progress tests changed.');
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned progress runtime changed: '.$file);
use Symfony\Component\Console\Helper\ProgressBar;
$widths=[];
foreach(['','0','1','5','30','120','-1','-0','+0',' 80suffix','1e2','wat','0.5','1e999','-1e999','2147483648','9223372036854775807','9223372036854775808','-9223372036854775809','1e19','1e20','-1e19'] as $value) { putenv('COLUMNS='.$value); $widths[]=['value'=>$value,'width'=>(new Symfony\Component\Console\Terminal())->getWidth()]; }
$file=fopen($argv[2],'wb'); fwrite($file,"{\n\"reference\":\"Pinned Symfony progress state, rendering and explicit custom placeholder callbacks.\",\n\"widths\":".json_encode($widths,JSON_THROW_ON_ERROR).",\n\"cases\":[\n"); $first=true;
try {
    foreach([8,16,32,64,128,256] as $verbosity) foreach([false,true] as $decorated) foreach([null,false,true] as $overwrite) foreach([null,1,3] as $frequency) foreach([-1,0,3,100] as $maximum) foreach([0,2] as $startAt) foreach([30,120] as $columns) {
        putenv('COLUMNS='.$columns);
        $buffer=new Symfony\Component\Console\Output\BufferedOutput($verbosity,$decorated);
        $bar=new ProgressBar($buffer,$maximum,0);
        if($overwrite!==null) $bar->setOverwrite($overwrite);
        if($frequency!==null) $bar->setRedrawFrequency($frequency);
        foreach(['elapsed'=>'1 s','remaining'=>'2 s','estimated'=>'3 s','memory'=>'16.0 MiB'] as $name=>$value) $bar->setPlaceholderFormatter($name,static fn()=>$value);
        $bar->setMessage('日');
        if($maximum===100) $bar->setFormat("%current%/%max% [%bar%]\n<info>%message%</info>");
        $frames=[];
        foreach([['start',null,$startAt],['advance',1],['advance',3],['maximum',2],['progress',-1],['finish'],['finish'],['start',null,0],['advance',2],['clear'],['display'],['finish']] as $action) {
            match($action[0]) { 'start'=>$bar->start($action[1],$action[2]),'advance'=>$bar->advance($action[1]),'maximum'=>$bar->setMaxSteps($action[1]),'progress'=>$bar->setProgress($action[1]),'finish'=>$bar->finish(),'clear'=>$bar->clear(),'display'=>$bar->display() };
            $frames[]=['action'=>$action,'output'=>$buffer->fetch(),'progress'=>$bar->getProgress(),'maximum'=>$bar->getMaxSteps(),'percent'=>$bar->getProgressPercent(),'offset'=>$bar->getBarOffset(),'width'=>$bar->getBarWidth()];
        }
        $row=compact('verbosity','decorated','overwrite','frequency','maximum','startAt','columns','frames')+['newline'=>PHP_EOL];
        fwrite($file,($first?'':",\n").json_encode($row,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)); $first=false;
    }
    fwrite($file,"\n]}\n");
} finally { fclose($file); }
