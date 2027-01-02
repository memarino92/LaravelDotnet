<?php
require $argv[3];
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-progress'];
if(hash_file('sha256',$argv[1].'/ProgressBarTest.php')!==$spec['files']['Tests/Helper/ProgressBarTest.php']) throw new RuntimeException('Original progress tests changed.');
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned progress runtime changed: '.$file);
use Symfony\Component\Console\Helper\ProgressBar;
$cases=[];
foreach([0,1,2] as $height) foreach([5,80] as $columns) foreach([false,true] as $decorated) foreach([8,16,32,256] as $verbosity) foreach([false,true] as $multiline) {
    putenv('COLUMNS='.$columns); $stream=fopen('php://memory','w+'); $sections=[]; $formatter=new Symfony\Component\Console\Formatter\OutputFormatter($decorated);
    $left=new Symfony\Component\Console\Output\ConsoleSectionOutput($stream,$sections,$verbosity,$decorated,$formatter);
    $right=new Symfony\Component\Console\Output\ConsoleSectionOutput($stream,$sections,$verbosity,$decorated,$formatter);
    $left->setMaxHeight($height); $right->setMaxHeight($height);
    $a=new ProgressBar($left,3,0); $b=new ProgressBar($right,5,0); $a->setRedrawFrequency(1); $b->setRedrawFrequency(1);
    $a->setFormat($multiline?"%current%/%max%\n<info>%message%</info>":'normal'); $b->setFormat($multiline?"%current%/%max%\n<info>%message%</info>":'normal');
    $a->setMessage('left 日本'); $b->setMessage('right 😀'); $frames=[];
    foreach(['a-start','b-start','a-advance','pause','pause','b-advance','resume','a-advance','resume','b-finish','a-clear','a-display','a-finish'] as $action) {
        match($action) { 'a-start'=>$a->start(), 'b-start'=>$b->start(null,1), 'a-advance'=>$a->advance(), 'pause'=>ProgressBar::pauseAll(), 'resume'=>ProgressBar::resumeAll(), 'b-advance'=>$b->advance(2), 'b-finish'=>$b->finish(), 'a-clear'=>$a->clear(), 'a-display'=>$a->display(), 'a-finish'=>$a->finish() };
        rewind($stream); $output=stream_get_contents($stream); ftruncate($stream,0); rewind($stream);
        $frames[]=compact('action','output')+['content'=>[$left->getContent(),$right->getContent()]];
    }
    fclose($stream); $cases[]=compact('height','columns','decorated','verbosity','multiline','frames')+['newline'=>PHP_EOL];
}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned progress bars in shared sections, reentrant pause/resume and OSC taskbar output independent of section tracking.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
